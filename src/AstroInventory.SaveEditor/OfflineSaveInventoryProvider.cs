using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;
using AstroInventory.Core.Services;
using AstroInventory.SaveEditor.Backup;
using AstroInventory.SaveEditor.Binary;

namespace AstroInventory.SaveEditor;

public sealed class OfflineSaveInventoryProvider : IInventoryProvider, IMissionProvider
{
    private readonly object _lock = new();
    private readonly IItemCatalogService _catalog;
    private readonly IMissionCatalogService _missionCatalog;
    private readonly AstroSaveModelMapper _legacyMapper;
    private readonly AstroSaveV53Mapper _v53Mapper;
    private readonly SaveBackupService _backupService;

    private string? _loadedSavePath;
    private AstroSaveContainerData? _container;
    private GvasDocument? _legacyDocument;
    private AstroSaveV53Document? _v53Document;
    private BackpackState _state;
    private MissionsSnapshot _missions;
    private bool _hasUnsavedChanges;

    public OperationMode Mode => OperationMode.Offline;
    public event EventHandler<BackpackState>? StateChanged;

    public string? LoadedSavePath
    {
        get { lock (_lock) return _loadedSavePath; }
    }

    public bool HasUnsavedChanges
    {
        get { lock (_lock) return _hasUnsavedChanges; }
    }

    public OfflineSaveInventoryProvider(IItemCatalogService catalog, SaveBackupService backupService, IMissionCatalogService? missionCatalog = null)
    {
        _catalog = catalog;
        _missionCatalog = missionCatalog ?? new MissionCatalogService(catalog);
        _legacyMapper = new AstroSaveModelMapper(catalog);
        _v53Mapper = new AstroSaveV53Mapper(catalog);
        _backupService = backupService;
        _state = new BackpackState
        {
            Mode = OperationMode.Offline,
            Slots = SlotDefinitions.CreateEmptySlots(),
            DiagnosticNote = "Nenhum arquivo .savegame carregado. Clique em 'Gerenciar Saves' para abrir um save."
        };
        _missions = new MissionsSnapshot
        {
            Mode = OperationMode.Offline,
            DiagnosticNote = "Carregue um arquivo .savegame para visualizar e gerenciar suas missões."
        };
    }

    public Task<BackpackState> LoadSaveAsync(string savePath, CancellationToken ct = default)
    {
        var fullPath = Path.GetFullPath(savePath);
        var container = AstroSaveContainer.ReadFromFile(fullPath);

        BackpackState snapshot;
        lock (_lock)
        {
            _loadedSavePath = fullPath;
            _container = container;
            _hasUnsavedChanges = false;

            if (AstroSaveV53Codec.TryParse(container.DecompressedPayload, out var v53Doc) && v53Doc is not null)
            {
                _v53Document = v53Doc;
                _legacyDocument = null;
                _state = _v53Mapper.ToBackpackState(v53Doc, fullPath, _state.SnapshotId + 1, false);
                _missions = _missionCatalog.EnrichSnapshot(_v53Mapper.ReadMissions(v53Doc, fullPath), includeCatalogAvailable: true);
            }
            else
            {
                _v53Document = null;
                _legacyDocument = GvasReader.Parse(container.DecompressedPayload);
                _state = _legacyMapper.ToBackpackState(_legacyDocument, fullPath, _state.SnapshotId + 1, false);
                _missions = new MissionsSnapshot
                {
                    Mode = OperationMode.Offline,
                    DiagnosticNote = "Save em formato legado GVAS — missões disponíveis apenas no formato v53 real do Astroneer."
                };
            }

            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(snapshot);
    }

    public async Task<(CommandResult Result, SaveBackupInfo? Backup)> SaveChangesAsync(string? summary = null, CancellationToken ct = default)
    {
        string savePath;
        byte[] headerPrefix;
        byte[] serializedPayload;

        lock (_lock)
        {
            if (_loadedSavePath is null || _container is null)
            {
                return (new CommandResult(Guid.NewGuid().ToString(), false, "Nenhum save carregado para gravar.", "NO_SAVE_LOADED"), null);
            }

            if (_v53Document is not null)
            {
                serializedPayload = AstroSaveV53Codec.Serialize(_v53Document);
            }
            else if (_legacyDocument is not null && _legacyDocument.IsGvas)
            {
                serializedPayload = GvasWriter.Serialize(_legacyDocument);
            }
            else
            {
                return (new CommandResult(Guid.NewGuid().ToString(), false, _legacyDocument?.ParseWarning ?? "Save em modo somente-leitura.", "READ_ONLY_SAVE"), null);
            }

            savePath = _loadedSavePath;
            headerPrefix = _container.HeaderPrefix12;
        }

        // MANDATORY backup before ANY write!
        var backup = await _backupService.CreateBackupAsync(savePath, summary ?? "Backup automático antes de salvar", ct);

        AstroSaveContainer.WriteAtomicValidated(savePath, serializedPayload, headerPrefix);

        BackpackState snapshot;
        lock (_lock)
        {
            _hasUnsavedChanges = false;
            _state.HasUnsavedChanges = false;
            _state.SnapshotId++;
            _state.CapturedAtUtc = DateTimeOffset.UtcNow;
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return (new CommandResult(Guid.NewGuid().ToString(), true, $"Save gravado com segurança. Backup criado: {backup.BackupFileName}"), backup);
    }

    public async Task<SaveBackupInfo> CreateManualBackupAsync(string? savePathOverride = null, string? summary = null, CancellationToken ct = default)
    {
        var path = savePathOverride ?? LoadedSavePath
            ?? throw new InvalidOperationException("Nenhum save carregado para fazer backup.");
        return await _backupService.CreateBackupAsync(path, summary ?? "Backup rápido manual", ct);
    }

    public async Task<IReadOnlyList<SaveBackupInfo>> ListBackupsAsync(string? savePathOverride = null, CancellationToken ct = default)
    {
        var path = savePathOverride ?? LoadedSavePath;
        if (string.IsNullOrWhiteSpace(path))
            return Array.Empty<SaveBackupInfo>();
        return await _backupService.ListBackupsAsync(path, ct);
    }

    public async Task<SaveBackupInfo> RestoreBackupAsync(string savePath, string backupPath, CancellationToken ct = default)
    {
        var safety = await _backupService.RestoreBackupAsync(savePath, backupPath, ct);
        if (LoadedSavePath is not null && string.Equals(Path.GetFullPath(LoadedSavePath), Path.GetFullPath(savePath), StringComparison.OrdinalIgnoreCase))
        {
            await LoadSaveAsync(savePath, ct);
        }
        return safety;
    }

    public Task<BackpackState> GetStateAsync(CancellationToken ct = default)
    {
        lock (_lock) return Task.FromResult(_state.Clone());
    }

    public Task<CommandResult> SpawnItemAsync(SpawnItemRequest request, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        var item = _catalog.GetById(request.ItemId);
        if (item is null)
            return Task.FromResult(new CommandResult(cmdId, false, $"Item '{request.ItemId}' não encontrado.", "ITEM_NOT_FOUND"));

        BackpackState snapshot;
        string slotIdUsed;
        lock (_lock)
        {
            if (_v53Document is not null)
            {
                return Task.FromResult(new CommandResult(
                    cmdId,
                    false,
                    "Para adicionar itens inéditos no save real v53, use o Modo Tempo Real (UE4SS) e salve o jogo. No Modo Offline v53 você pode remover itens, ajustar cargas, editar Bytes e concluir missões com segurança byte-exact.",
                    "OFFLINE_V53_ADD_UNSUPPORTED"));
            }

            if (_legacyDocument is null || !_legacyDocument.IsGvas)
                return Task.FromResult(new CommandResult(cmdId, false, "Carregue um arquivo .savegame válido primeiro.", "NO_SAVE_LOADED"));

            var target = request.Target == SpawnTarget.BackpackSlot && !string.IsNullOrWhiteSpace(request.SlotId)
                ? _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, request.SlotId, StringComparison.OrdinalIgnoreCase))
                : _state.Slots.FirstOrDefault(s => !s.Occupied && item.AllowedSlotGroups.Contains(s.Group))
                    ?? _state.Slots.FirstOrDefault(s => !s.Occupied);

            if (target is null)
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum slot livre na mochila do save.", "NO_FREE_SLOT"));

            ApplyItemToSlot(target, item, request.Amount);
            AstroSaveModelMapper.WriteSlot(_legacyDocument, target);
            MarkDirty();
            slotIdUsed = target.SlotId;
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"'{item.NamePt}' adicionado em {slotIdUsed} (lembre-se de salvar)."));
    }

    public Task<CommandResult> RemoveSlotItemAsync(string slotId, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        lock (_lock)
        {
            var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, slotId, StringComparison.OrdinalIgnoreCase));
            if (slot is null)
                return Task.FromResult(new CommandResult(cmdId, false, $"Slot inválido: {slotId}", "INVALID_SLOT"));

            if (_v53Document is not null)
            {
                if (!_v53Mapper.RemoveSlotItem(_v53Document, slotId))
                    return Task.FromResult(new CommandResult(cmdId, false, $"Não foi possível limpar o slot {slotId} no save v53.", "SLOT_REMOVE_FAILED"));
                ClearSlot(slot);
                MarkDirty();
                snapshot = _state.Clone();
            }
            else if (_legacyDocument is not null && _legacyDocument.IsGvas)
            {
                ClearSlot(slot);
                AstroSaveModelMapper.WriteSlot(_legacyDocument, slot);
                MarkDirty();
                snapshot = _state.Clone();
            }
            else
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));
            }
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Slot {slotId} limpo (lembre-se de salvar)."));
    }

    public Task<CommandResult> ClearBackpackAsync(ClearBackpackRequest request, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        lock (_lock)
        {
            if (_v53Document is null && (_legacyDocument is null || !_legacyDocument.IsGvas))
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));

            foreach (var slot in _state.Slots)
            {
                if (slot.Group == SlotGroup.Main ||
                    (slot.Group == SlotGroup.Aux && request.IncludeAux) ||
                    (slot.Group == SlotGroup.TerrainTool && request.IncludeTerrainTool))
                {
                    if (_v53Document is not null)
                        _v53Mapper.RemoveSlotItem(_v53Document, slot.SlotId);
                    else if (_legacyDocument is not null)
                        AstroSaveModelMapper.WriteSlot(_legacyDocument, slot);

                    ClearSlot(slot);
                }
            }

            MarkDirty();
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, "Mochila do save esvaziada (lembre-se de salvar)."));
    }

    public Task<CommandResult> SetItemAmountAsync(SetAmountRequest request, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        lock (_lock)
        {
            var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, request.SlotId, StringComparison.OrdinalIgnoreCase));
            if (slot is null || !slot.Occupied)
                return Task.FromResult(new CommandResult(cmdId, false, $"Slot '{request.SlotId}' está vazio.", "SLOT_EMPTY"));

            var ratio = request.FillRatio.HasValue
                ? Math.Clamp(request.FillRatio.Value, 0.0, 1.0)
                : Math.Clamp((request.Amount ?? slot.Amount) / (double)Math.Max(1, slot.MaxAmount), 0.0, 1.0);

            if (_v53Document is not null)
            {
                if (!_v53Mapper.SetSlotItemAmount(_v53Document, request.SlotId, ratio))
                    return Task.FromResult(new CommandResult(cmdId, false, $"Item em {request.SlotId} não possui campo Amount editável.", "AMOUNT_UNEDITABLE"));

                slot.CanisterFillRatio = ratio;
                slot.Amount = (int)Math.Round(ratio * Math.Max(1, slot.MaxAmount));
                MarkDirty();
                snapshot = _state.Clone();
            }
            else if (_legacyDocument is not null && _legacyDocument.IsGvas)
            {
                if (request.FillRatio.HasValue)
                {
                    slot.CanisterFillRatio = ratio;
                    slot.Amount = (int)Math.Round(slot.MaxAmount * ratio);
                }
                else if (request.Amount.HasValue)
                {
                    slot.Amount = Math.Clamp(request.Amount.Value, 0, Math.Max(1, slot.MaxAmount));
                    if (slot.CanisterFillRatio.HasValue && slot.MaxAmount > 0)
                        slot.CanisterFillRatio = (double)slot.Amount / slot.MaxAmount;
                }
                AstroSaveModelMapper.WriteSlot(_legacyDocument, slot);
                MarkDirty();
                snapshot = _state.Clone();
            }
            else
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));
            }
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Carga de {request.SlotId} atualizada (lembre-se de salvar)."));
    }

    public Task<CommandResult> ApplyKitAsync(KitPreset preset, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        var applied = 0;

        lock (_lock)
        {
            if (_v53Document is not null)
            {
                return Task.FromResult(new CommandResult(
                    cmdId,
                    false,
                    "Aplicar kits completos está disponível no Modo Tempo Real (UE4SS) e Demo.",
                    "OFFLINE_V53_KIT_UNSUPPORTED"));
            }

            if (_legacyDocument is null || !_legacyDocument.IsGvas)
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));

            if (preset.ClearBeforeApply)
            {
                foreach (var slot in _state.Slots.Where(s => s.Group != SlotGroup.TerrainTool))
                {
                    ClearSlot(slot);
                    AstroSaveModelMapper.WriteSlot(_legacyDocument, slot);
                }
            }

            foreach (var entry in preset.Entries)
            {
                var item = _catalog.GetById(entry.ItemId);
                var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, entry.SlotId, StringComparison.OrdinalIgnoreCase));
                if (item is null || slot is null) continue;

                ApplyItemToSlot(slot, item, entry.Amount);
                AstroSaveModelMapper.WriteSlot(_legacyDocument, slot);
                applied++;
            }

            MarkDirty();
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Kit '{preset.Name}' aplicado ({applied} itens). Clique em 'Salvar Save' para gravar."));
    }

    public Task<CommandResult> ExecuteUtilityAsync(UtilityActionRequest request, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        string msg;

        lock (_lock)
        {
            if (_v53Document is null && (_legacyDocument is null || !_legacyDocument.IsGvas))
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));

            switch (request.Action)
            {
                case UtilityActionType.SetBytes:
                case UtilityActionType.AddBytes:
                    var targetBytes = request.Action == UtilityActionType.AddBytes
                        ? Math.Max(0, _state.Vitals.ResearchBytes + (request.NumericValue ?? 0))
                        : Math.Max(0, request.NumericValue ?? 0);

                    if (_v53Document is not null)
                    {
                        if (!_v53Mapper.WriteResearchBytes(_v53Document, targetBytes))
                            return Task.FromResult(new CommandResult(cmdId, false, "CurrentPointBalance não encontrado neste save.", "BYTES_NOT_FOUND"));
                    }
                    else if (_legacyDocument is not null)
                    {
                        AstroSaveModelMapper.WriteBytesBalance(_legacyDocument, targetBytes);
                    }

                    _state.Vitals.ResearchBytes = targetBytes;
                    msg = $"Bytes atualizados para {targetBytes:N0} (lembre-se de salvar).";
                    break;
                case UtilityActionType.RefillOxygen:
                case UtilityActionType.RefillPower:
                    return Task.FromResult(new CommandResult(cmdId, false, "Recarga instantânea de O₂/Energia está disponível apenas no Modo Tempo Real.", "REALTIME_ONLY"));
                default:
                    return Task.FromResult(new CommandResult(cmdId, false, "Ação utilitária desconhecida.", "UNKNOWN_ACTION"));
            }

            MarkDirty();
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, msg));
    }

    // --- IMissionProvider ---
    public Task<MissionsSnapshot> GetMissionsAsync(CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult(_missions);
        }
    }

    public Task<CommandResult> CompleteMissionAsync(string missionId, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        lock (_lock)
        {
            if (_v53Document is null)
                return Task.FromResult(new CommandResult(cmdId, false, "Carregue um save v53 real para concluir missões offline.", "NO_V53_SAVE"));

            if (!_v53Mapper.CompleteMission(_v53Document, missionId))
                return Task.FromResult(new CommandResult(
                    cmdId,
                    false,
                    "No modo Offline v53 você pode concluir missões Ativas. Para ativar ou concluir missões Disponíveis, use o Modo Tempo Real (UE4SS).",
                    "MISSION_NOT_ACTIVE"));

            _missions = _missionCatalog.EnrichSnapshot(_v53Mapper.ReadMissions(_v53Document, _loadedSavePath), includeCatalogAvailable: true);
            MarkDirty();
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Missão '{missionId}' marcada como concluída (lembre-se de salvar o save!)."));
    }

    public Task<CommandResult> ActivateMissionAsync(string missionId, CancellationToken ct = default) =>
        Task.FromResult(new CommandResult(Guid.NewGuid().ToString(), false, "Ativar missões diretamente está disponível no Modo Tempo Real (UE4SS).", "REALTIME_ONLY"));

    public Task<CommandResult> ClaimMissionRewardAsync(string missionId, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        lock (_lock)
        {
            if (_v53Document is null)
                return Task.FromResult(new CommandResult(cmdId, false, "Carregue um save v53 real primeiro.", "NO_V53_SAVE"));

            if (!_v53Mapper.ClaimMissionReward(_v53Document, missionId))
                return Task.FromResult(new CommandResult(cmdId, false, $"Flag bPendingReward não encontrada para '{missionId}'.", "REWARD_NOT_FOUND"));

            _missions = _missionCatalog.EnrichSnapshot(_v53Mapper.ReadMissions(_v53Document, _loadedSavePath), includeCatalogAvailable: true);
            MarkDirty();
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Recompensa pendente limpa para '{missionId}' (lembre-se de salvar)."));
    }

    public Task<CommandResult> CompleteAllMissionsAsync(CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        var count = 0;
        lock (_lock)
        {
            if (_v53Document is null)
                return Task.FromResult(new CommandResult(cmdId, false, "Carregue um save v53 real primeiro.", "NO_V53_SAVE"));

            var activeIds = _missions.Missions
                .Where(m => m.Status == MissionStatus.Active)
                .Select(m => m.MissionId)
                .ToList();

            foreach (var id in activeIds)
            {
                if (_v53Mapper.CompleteMission(_v53Document, id))
                    count++;
            }

            if (count > 0)
            {
                _missions = _missionCatalog.EnrichSnapshot(_v53Mapper.ReadMissions(_v53Document, _loadedSavePath), includeCatalogAvailable: true);
                MarkDirty();
            }
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"{count} missão(ões) ativa(s) concluída(s) (lembre-se de salvar o save!)."));
    }

    private void MarkDirty()
    {
        _hasUnsavedChanges = true;
        _state.HasUnsavedChanges = true;
        _state.SnapshotId++;
        _state.CapturedAtUtc = DateTimeOffset.UtcNow;
    }

    private static void ApplyItemToSlot(SlotState slot, CatalogItem item, int? requestedAmount)
    {
        var max = Math.Max(1, item.MaxAmount);
        var amount = requestedAmount.HasValue
            ? Math.Clamp(requestedAmount.Value, 0, max)
            : Math.Clamp(item.DefaultAmount, 1, max);

        slot.Occupied = true;
        slot.ItemId = item.Id;
        slot.DisplayName = item.NamePt;
        slot.BlueprintPath = item.BlueprintPath;
        slot.ItemTypePath = item.ItemTypePath;
        slot.Amount = amount;
        slot.MaxAmount = max;
        slot.IsStackableOrPartial = item.IsStackable || item.Category == ItemCategory.Canister;
        slot.CanisterFillRatio = item.Category == ItemCategory.Canister ? (double)amount / max : null;
    }

    private static void ClearSlot(SlotState slot)
    {
        slot.Occupied = false;
        slot.ItemId = null;
        slot.DisplayName = null;
        slot.BlueprintPath = null;
        slot.ItemTypePath = null;
        slot.StoredSubItemTypePath = null;
        slot.Amount = 0;
        slot.MaxAmount = 1;
        slot.IsStackableOrPartial = false;
        slot.CanisterFillRatio = null;
    }
}
