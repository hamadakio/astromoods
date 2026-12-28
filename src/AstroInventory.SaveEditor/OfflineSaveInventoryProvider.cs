using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;
using AstroInventory.SaveEditor.Backup;
using AstroInventory.SaveEditor.Binary;

namespace AstroInventory.SaveEditor;

public sealed class OfflineSaveInventoryProvider : IInventoryProvider
{
    private readonly object _lock = new();
    private readonly IItemCatalogService _catalog;
    private readonly AstroSaveModelMapper _mapper;
    private readonly SaveBackupService _backupService;

    private string? _loadedSavePath;
    private AstroSaveContainerData? _container;
    private GvasDocument? _document;
    private BackpackState _state;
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

    public OfflineSaveInventoryProvider(IItemCatalogService catalog, SaveBackupService backupService)
    {
        _catalog = catalog;
        _mapper = new AstroSaveModelMapper(catalog);
        _backupService = backupService;
        _state = new BackpackState
        {
            Mode = OperationMode.Offline,
            Slots = SlotDefinitions.CreateEmptySlots(),
            DiagnosticNote = "Nenhum arquivo .savegame carregado. Clique em 'Gerenciar Saves' para abrir um save."
        };
    }

    public Task<BackpackState> LoadSaveAsync(string savePath, CancellationToken ct = default)
    {
        var fullPath = Path.GetFullPath(savePath);
        var container = AstroSaveContainer.ReadFromFile(fullPath);
        var document = GvasReader.Parse(container.DecompressedPayload);

        BackpackState snapshot;
        lock (_lock)
        {
            _loadedSavePath = fullPath;
            _container = container;
            _document = document;
            _hasUnsavedChanges = false;
            _state = _mapper.ToBackpackState(document, fullPath, _state.SnapshotId + 1, false);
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
            if (_loadedSavePath is null || _container is null || _document is null)
            {
                return (new CommandResult(Guid.NewGuid().ToString(), false, "Nenhum save carregado para gravar.", "NO_SAVE_LOADED"), null);
            }

            if (!_document.IsGvas)
            {
                return (new CommandResult(Guid.NewGuid().ToString(), false, _document.ParseWarning ?? "Save em modo somente-leitura.", "READ_ONLY_SAVE"), null);
            }

            savePath = _loadedSavePath;
            headerPrefix = _container.HeaderPrefix12;
            serializedPayload = GvasWriter.Serialize(_document);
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
        {
            return Array.Empty<SaveBackupInfo>();
        }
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
        lock (_lock)
        {
            return Task.FromResult(_state.Clone());
        }
    }

    public Task<CommandResult> SpawnItemAsync(SpawnItemRequest request, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        var item = _catalog.GetById(request.ItemId);
        if (item is null)
        {
            return Task.FromResult(new CommandResult(cmdId, false, $"Item '{request.ItemId}' não encontrado.", "ITEM_NOT_FOUND"));
        }

        BackpackState snapshot;
        string slotIdUsed;
        lock (_lock)
        {
            if (_document is null || !_document.IsGvas)
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Carregue um arquivo .savegame válido primeiro.", "NO_SAVE_LOADED"));
            }

            var target = request.Target == SpawnTarget.BackpackSlot && !string.IsNullOrWhiteSpace(request.SlotId)
                ? _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, request.SlotId, StringComparison.OrdinalIgnoreCase))
                : _state.Slots.FirstOrDefault(s => !s.Occupied && item.AllowedSlotGroups.Contains(s.Group))
                    ?? _state.Slots.FirstOrDefault(s => !s.Occupied);

            if (target is null)
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum slot livre na mochila do save.", "NO_FREE_SLOT"));
            }

            ApplyItemToSlot(target, item, request.Amount);
            AstroSaveModelMapper.WriteSlot(_document, target);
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
            if (_document is null || !_document.IsGvas)
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));
            }

            var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, slotId, StringComparison.OrdinalIgnoreCase));
            if (slot is null)
            {
                return Task.FromResult(new CommandResult(cmdId, false, $"Slot inválido: {slotId}", "INVALID_SLOT"));
            }

            ClearSlot(slot);
            AstroSaveModelMapper.WriteSlot(_document, slot);
            MarkDirty();
            snapshot = _state.Clone();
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
            if (_document is null || !_document.IsGvas)
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));
            }

            foreach (var slot in _state.Slots)
            {
                if (slot.Group == SlotGroup.Main ||
                    (slot.Group == SlotGroup.Aux && request.IncludeAux) ||
                    (slot.Group == SlotGroup.TerrainTool && request.IncludeTerrainTool))
                {
                    ClearSlot(slot);
                    AstroSaveModelMapper.WriteSlot(_document, slot);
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
            if (_document is null || !_document.IsGvas)
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));
            }

            var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, request.SlotId, StringComparison.OrdinalIgnoreCase));
            if (slot is null || !slot.Occupied)
            {
                return Task.FromResult(new CommandResult(cmdId, false, $"Slot '{request.SlotId}' está vazio.", "SLOT_EMPTY"));
            }

            if (request.FillRatio.HasValue)
            {
                var ratio = Math.Clamp(request.FillRatio.Value, 0.0, 1.0);
                slot.CanisterFillRatio = ratio;
                slot.Amount = (int)Math.Round(slot.MaxAmount * ratio);
            }
            else if (request.Amount.HasValue)
            {
                slot.Amount = Math.Clamp(request.Amount.Value, 0, Math.Max(1, slot.MaxAmount));
                if (slot.CanisterFillRatio.HasValue && slot.MaxAmount > 0)
                {
                    slot.CanisterFillRatio = (double)slot.Amount / slot.MaxAmount;
                }
            }

            AstroSaveModelMapper.WriteSlot(_document, slot);
            MarkDirty();
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Quantidade de {request.SlotId} atualizada (lembre-se de salvar)."));
    }

    public Task<CommandResult> ApplyKitAsync(KitPreset preset, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        var applied = 0;

        lock (_lock)
        {
            if (_document is null || !_document.IsGvas)
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));
            }

            if (preset.ClearBeforeApply)
            {
                foreach (var slot in _state.Slots.Where(s => s.Group != SlotGroup.TerrainTool))
                {
                    ClearSlot(slot);
                    AstroSaveModelMapper.WriteSlot(_document, slot);
                }
            }

            foreach (var entry in preset.Entries)
            {
                var item = _catalog.GetById(entry.ItemId);
                var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, entry.SlotId, StringComparison.OrdinalIgnoreCase));
                if (item is null || slot is null) continue;

                ApplyItemToSlot(slot, item, entry.Amount);
                AstroSaveModelMapper.WriteSlot(_document, slot);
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
            if (_document is null || !_document.IsGvas)
            {
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum save carregado.", "NO_SAVE_LOADED"));
            }

            switch (request.Action)
            {
                case UtilityActionType.SetBytes:
                    var newBytes = Math.Max(0, request.NumericValue ?? 0);
                    AstroSaveModelMapper.WriteBytesBalance(_document, newBytes);
                    _state.Vitals.ResearchBytes = newBytes;
                    msg = $"Bytes atualizados para {newBytes:N0} (lembre-se de salvar).";
                    break;
                case UtilityActionType.AddBytes:
                    var addedBytes = Math.Max(0, _state.Vitals.ResearchBytes + (request.NumericValue ?? 0));
                    AstroSaveModelMapper.WriteBytesBalance(_document, addedBytes);
                    _state.Vitals.ResearchBytes = addedBytes;
                    msg = $"Bytes somados para {addedBytes:N0} (lembre-se de salvar).";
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
