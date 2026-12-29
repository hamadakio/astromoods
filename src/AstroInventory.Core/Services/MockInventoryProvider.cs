using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;

namespace AstroInventory.Core.Services;

public sealed class MockInventoryProvider : IInventoryProvider, IMissionProvider
{
    private readonly object _lock = new();
    private readonly IItemCatalogService _catalog;
    private readonly IMissionCatalogService _missionCatalog;
    private BackpackState _state;
    private readonly List<MissionInfo> _missions;

    public OperationMode Mode => OperationMode.Demo;
    public event EventHandler<BackpackState>? StateChanged;

    public MockInventoryProvider(IItemCatalogService catalog, IMissionCatalogService? missionCatalog = null)
    {
        _catalog = catalog;
        _missionCatalog = missionCatalog ?? new MissionCatalogService(catalog);
        _state = BuildInitialState();
        _missions = BuildInitialMissions();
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
            return Task.FromResult(new CommandResult(cmdId, false, $"Item '{request.ItemId}' não encontrado no catálogo.", "ITEM_NOT_FOUND"));
        }

        BackpackState snapshot;
        string targetSlotLabel;
        lock (_lock)
        {
            SlotState? targetSlot = null;

            if (request.Target == SpawnTarget.BackpackSlot && !string.IsNullOrWhiteSpace(request.SlotId))
            {
                targetSlot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, request.SlotId, StringComparison.OrdinalIgnoreCase));
            }
            else if (request.Target == SpawnTarget.FirstFreeSlot)
            {
                targetSlot = _state.Slots.FirstOrDefault(s => !s.Occupied && item.AllowedSlotGroups.Contains(s.Group))
                    ?? _state.Slots.FirstOrDefault(s => !s.Occupied);
            }
            if (item.Tier >= 2 || request.Target == SpawnTarget.NearPlayer)
            {
                _state.SnapshotId++;
                _state.CapturedAtUtc = DateTimeOffset.UtcNow;
                snapshot = _state.Clone();
                StateChanged?.Invoke(this, snapshot);
                var tierLabel = item.Tier >= 2 ? $" (T{item.Tier})" : string.Empty;
                return Task.FromResult(new CommandResult(cmdId, true, $"[Demo] '{item.NamePt}'{tierLabel} spawnado no chão próximo ao jogador."));
            }

            if (targetSlot is null)
            {
                if (request.FallbackSpawnNearPlayer)
                {
                    return Task.FromResult(new CommandResult(cmdId, true, $"[Demo] Mochila cheia — '{item.NamePt}' spawnado próximo ao jogador."));
                }
                return Task.FromResult(new CommandResult(cmdId, false, "Nenhum slot livre disponível.", "NO_FREE_SLOT"));
            }

            ApplyItemToSlot(targetSlot, item, request.Amount);
            targetSlotLabel = targetSlot.SlotId;
            _state.SnapshotId++;
            _state.CapturedAtUtc = DateTimeOffset.UtcNow;
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"'{item.NamePt}' colocado em {targetSlotLabel}."));
    }

    public Task<CommandResult> RemoveSlotItemAsync(string slotId, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        lock (_lock)
        {
            var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, slotId, StringComparison.OrdinalIgnoreCase));
            if (slot is null)
            {
                return Task.FromResult(new CommandResult(cmdId, false, $"Slot inválido: {slotId}", "INVALID_SLOT"));
            }

            ClearSlot(slot);
            _state.SnapshotId++;
            _state.CapturedAtUtc = DateTimeOffset.UtcNow;
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Slot {slotId} esvaziado."));
    }

    public Task<CommandResult> ClearBackpackAsync(ClearBackpackRequest request, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        int cleared = 0;

        lock (_lock)
        {
            foreach (var slot in _state.Slots)
            {
                if (slot.Group == SlotGroup.Main ||
                    (slot.Group == SlotGroup.Aux && request.IncludeAux) ||
                    (slot.Group == SlotGroup.TerrainTool && request.IncludeTerrainTool))
                {
                    if (slot.Occupied)
                    {
                        cleared++;
                    }
                    ClearSlot(slot);
                }
            }

            _state.SnapshotId++;
            _state.CapturedAtUtc = DateTimeOffset.UtcNow;
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"{cleared} slot(s) limpo(s)."));
    }

    public Task<CommandResult> SetItemAmountAsync(SetAmountRequest request, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;

        lock (_lock)
        {
            var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, request.SlotId, StringComparison.OrdinalIgnoreCase));
            if (slot is null || !slot.Occupied)
            {
                return Task.FromResult(new CommandResult(cmdId, false, $"Slot '{request.SlotId}' está vazio ou inválido.", "SLOT_EMPTY"));
            }

            if (request.FillRatio.HasValue)
            {
                var clampedRatio = Math.Clamp(request.FillRatio.Value, 0.0, 1.0);
                slot.CanisterFillRatio = clampedRatio;
                slot.Amount = (int)Math.Round(slot.MaxAmount * clampedRatio);
            }
            else if (request.Amount.HasValue)
            {
                slot.Amount = Math.Clamp(request.Amount.Value, 0, Math.Max(1, slot.MaxAmount));
                if (slot.CanisterFillRatio.HasValue && slot.MaxAmount > 0)
                {
                    slot.CanisterFillRatio = (double)slot.Amount / slot.MaxAmount;
                }
            }

            _state.SnapshotId++;
            _state.CapturedAtUtc = DateTimeOffset.UtcNow;
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Quantidade de {request.SlotId} atualizada."));
    }

    public Task<CommandResult> ApplyKitAsync(KitPreset preset, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        int applied = 0;

        lock (_lock)
        {
            if (preset.ClearBeforeApply)
            {
                foreach (var slot in _state.Slots.Where(s => s.Group != SlotGroup.TerrainTool))
                {
                    ClearSlot(slot);
                }
            }

            foreach (var entry in preset.Entries)
            {
                var item = _catalog.GetById(entry.ItemId);
                var slot = _state.Slots.FirstOrDefault(s => string.Equals(s.SlotId, entry.SlotId, StringComparison.OrdinalIgnoreCase));
                if (item is null || slot is null)
                {
                    continue;
                }

                ApplyItemToSlot(slot, item, entry.Amount);
                applied++;
            }

            _state.SnapshotId++;
            _state.CapturedAtUtc = DateTimeOffset.UtcNow;
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, $"Kit '{preset.Name}' aplicado ({applied} itens)."));
    }

    public Task<CommandResult> ExecuteUtilityAsync(UtilityActionRequest request, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        BackpackState snapshot;
        string msg;

        lock (_lock)
        {
            switch (request.Action)
            {
                case UtilityActionType.RefillOxygen:
                    _state.Vitals.OxygenRatio = 1.0;
                    msg = "Oxigênio preenchido em 100%.";
                    break;
                case UtilityActionType.RefillPower:
                    _state.Vitals.PowerRatio = 1.0;
                    msg = "Energia da mochila preenchida em 100%.";
                    break;
                case UtilityActionType.SetBytes:
                    _state.Vitals.ResearchBytes = Math.Max(0, request.NumericValue ?? _state.Vitals.ResearchBytes);
                    msg = $"Bytes ajustados para {_state.Vitals.ResearchBytes:N0}.";
                    break;
                case UtilityActionType.AddBytes:
                    var delta = request.NumericValue ?? 0;
                    _state.Vitals.ResearchBytes = Math.Max(0, _state.Vitals.ResearchBytes + delta);
                    msg = $"{delta:+#,0;-#,0;0} Bytes aplicados (total: {_state.Vitals.ResearchBytes:N0}).";
                    break;
                default:
                    return Task.FromResult(new CommandResult(cmdId, false, "Ação utilitária desconhecida.", "UNKNOWN_ACTION"));
            }

            _state.SnapshotId++;
            _state.CapturedAtUtc = DateTimeOffset.UtcNow;
            snapshot = _state.Clone();
        }

        StateChanged?.Invoke(this, snapshot);
        return Task.FromResult(new CommandResult(cmdId, true, msg));
    }

    private BackpackState BuildInitialState()
    {
        var state = new BackpackState
        {
            Mode = OperationMode.Demo,
            SnapshotId = 1,
            CapturedAtUtc = DateTimeOffset.UtcNow,
            World = new WorldContext
            {
                InGameplay = true,
                SaveName = "SYLVA_DEMO",
                IsCreativeMode = false,
                PlayerName = "AstroDemo"
            },
            Vitals = new PlayerVitals
            {
                OxygenRatio = 0.88,
                PowerRatio = 0.92,
                ResearchBytes = 12500
            },
            Slots = SlotDefinitions.CreateEmptySlots(),
            DiagnosticNote = "Modo Demo ativo — experimente arrastar itens, ajustar cargas e aplicar kits."
        };

        Seed(state, "main_0", "compound", 100);
        Seed(state, "main_1", "resin", 100);
        Seed(state, "main_2", "tether_bundle", 100);
        Seed(state, "main_3", "small_canister", 100);
        Seed(state, "aux_left", "worklight", 1);
        Seed(state, "aux_right", "qt_rtg", 1);
        Seed(state, "tool_0", "augment_wide", 1);
        Seed(state, "tool_1", "augment_boost", 1);

        return state;
    }

    private void Seed(BackpackState state, string slotId, string itemId, int? amount)
    {
        var item = _catalog.GetById(itemId);
        var slot = state.Slots.FirstOrDefault(s => s.SlotId == slotId);
        if (item is not null && slot is not null)
        {
            ApplyItemToSlot(slot, item, amount);
        }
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

    public Task<MissionsSnapshot> GetMissionsAsync(CancellationToken ct = default)
    {
        MissionsSnapshot raw;
        lock (_lock)
        {
            var copy = _missions.Select(CloneMission).ToList();
            raw = new MissionsSnapshot
            {
                Mode = OperationMode.Demo,
                Missions = copy,
                ActiveCount = copy.Count(m => m.Status == MissionStatus.Active),
                CompletedCount = copy.Count(m => m.Status == MissionStatus.Completed),
                AvailableCount = copy.Count(m => m.Status == MissionStatus.Available),
                TotalCount = copy.Count,
                DiagnosticNote = "Modo Demo — missões simuladas com exemplos de objetivos, recompensas e cadeia."
            };
        }

        return Task.FromResult(_missionCatalog.EnrichSnapshot(raw, includeCatalogAvailable: false));
    }

    public Task<CommandResult> CompleteMissionAsync(string missionId, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        lock (_lock)
        {
            var mission = _missions.FirstOrDefault(m => string.Equals(m.MissionId, missionId, StringComparison.OrdinalIgnoreCase));
            if (mission is null)
                return Task.FromResult(new CommandResult(cmdId, false, $"Missão '{missionId}' não encontrada.", "MISSION_NOT_FOUND"));

            mission.Status = MissionStatus.Completed;
            mission.HasPendingReward = mission.ByteReward > 0;
            foreach (var obj in mission.Objectives)
            {
                obj.Progress = obj.Goal;
                obj.IsComplete = true;
            }
            return Task.FromResult(new CommandResult(cmdId, true, $"[Demo] Missão '{mission.Title}' concluída!"));
        }
    }

    public Task<CommandResult> ActivateMissionAsync(string missionId, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        lock (_lock)
        {
            var mission = _missions.FirstOrDefault(m => string.Equals(m.MissionId, missionId, StringComparison.OrdinalIgnoreCase));
            if (mission is null)
                return Task.FromResult(new CommandResult(cmdId, false, $"Missão '{missionId}' não encontrada.", "MISSION_NOT_FOUND"));

            mission.Status = MissionStatus.Active;
            return Task.FromResult(new CommandResult(cmdId, true, $"[Demo] Missão '{mission.Title}' ativada!"));
        }
    }

    public Task<CommandResult> ClaimMissionRewardAsync(string missionId, CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        lock (_lock)
        {
            var mission = _missions.FirstOrDefault(m => string.Equals(m.MissionId, missionId, StringComparison.OrdinalIgnoreCase));
            if (mission is null)
                return Task.FromResult(new CommandResult(cmdId, false, $"Missão '{missionId}' não encontrada.", "MISSION_NOT_FOUND"));

            mission.HasPendingReward = false;
            if (mission.ByteReward > 0)
            {
                _state.Vitals.ResearchBytes += mission.ByteReward;
                _state.SnapshotId++;
                _state.CapturedAtUtc = DateTimeOffset.UtcNow;
                StateChanged?.Invoke(this, _state.Clone());
            }
            return Task.FromResult(new CommandResult(cmdId, true, $"[Demo] Recompensa de '{mission.Title}' resgatada!"));
        }
    }

    public Task<CommandResult> CompleteAllMissionsAsync(CancellationToken ct = default)
    {
        var cmdId = Guid.NewGuid().ToString();
        lock (_lock)
        {
            var count = 0;
            foreach (var m in _missions.Where(m => m.Status != MissionStatus.Completed))
            {
                m.Status = MissionStatus.Completed;
                foreach (var obj in m.Objectives)
                {
                    obj.Progress = obj.Goal;
                    obj.IsComplete = true;
                }
                count++;
            }
            return Task.FromResult(new CommandResult(cmdId, true, $"[Demo] {count} missão(ões) marcada(s) como concluída(s)!"));
        }
    }

    private static List<MissionInfo> BuildInitialMissions() =>
    [
        new MissionInfo
        {
            MissionId = "Sylva_Base_01",
            Title = "Estabelecendo Base em Sylva",
            Description = "Configure sua primeira linha de produção no abrigo inicial imprimindo uma Impressora Média.",
            Category = "Linha Principal",
            ThemeName = "Demo",
            Status = MissionStatus.Active,
            ByteReward = 500,
            DeliveryType = "Entrega via Plataforma",
            Objectives =
            [
                new MissionObjectiveInfo
                {
                    Description = "Imprima uma Impressora Média",
                    ObjectiveType = "Imprimir",
                    Planet = "Sylva",
                    Progress = 0,
                    Goal = 1,
                    TargetItems = [new MissionItemRef { ItemId = "medium_printer", DisplayName = "Impressora Média", Quantity = 1, RewardKind = "Target" }]
                }
            ],
            RewardItems =
            [
                new MissionItemRef { ItemId = "platform_medium_a", DisplayName = "Plataforma Média A", Quantity = 1, RewardKind = "Item" },
                new MissionItemRef { ItemId = "small_solar", DisplayName = "Painel Solar Pequeno", Quantity = 1, RewardKind = "Item" }
            ],
            ResearchRewards =
            [
                new MissionItemRef { ItemId = "smelter", DisplayName = "Fornalha de Fundição", Quantity = 1, RewardKind = "Research" }
            ],
            NextMissions = [new MissionLinkRef { MissionId = "Sylva_Smelter_02", Title = "Fundição Básica", ChainOrder = 2 }]
        },
        new MissionInfo
        {
            MissionId = "Sylva_Smelter_02",
            Title = "Fundição Básica",
            Description = "Colete Laterita nas cavernas de Sylva e refine Alumínio na Fornalha de Fundição.",
            Category = "Linha Principal",
            ThemeName = "Demo",
            Status = MissionStatus.Active,
            ByteReward = 750,
            DeliveryType = "Entrega via Plataforma",
            Objectives =
            [
                new MissionObjectiveInfo
                {
                    Description = "Fundir Alumínio na Fornalha",
                    ObjectiveType = "Criar",
                    Planet = "Sylva",
                    Progress = 1,
                    Goal = 2,
                    TargetItems = [new MissionItemRef { ItemId = "aluminum", DisplayName = "Alumínio", Quantity = 2, RewardKind = "Target" }]
                }
            ],
            RewardItems =
            [
                new MissionItemRef { ItemId = "medium_storage", DisplayName = "Armazenamento Médio", Quantity = 1, RewardKind = "Item" }
            ],
            ResearchRewards =
            [
                new MissionItemRef { ItemId = "small_shuttle", DisplayName = "Ônibus Espacial Pequeno", Quantity = 1, RewardKind = "Research" }
            ],
            Prerequisites = [new MissionLinkRef { MissionId = "Sylva_Base_01", Title = "Estabelecendo Base em Sylva", ChainOrder = 1 }],
            NextMissions = [new MissionLinkRef { MissionId = "Desolo_Launch_03", Title = "Viagem para Desolo", ChainOrder = 1 }]
        },
        new MissionInfo
        {
            MissionId = "Desolo_Launch_03",
            Title = "Viagem para Desolo",
            Description = "Use o Ônibus Espacial para pousar na lua Desolo e buscar Volframita.",
            Category = "Exploração",
            ThemeName = "Demo",
            Status = MissionStatus.Available,
            ByteReward = 1200,
            DeliveryType = "Entrega via Plataforma",
            Objectives =
            [
                new MissionObjectiveInfo
                {
                    Description = "Aterrissar em Desolo",
                    ObjectiveType = "Pousar",
                    Planet = "Desolo",
                    Progress = 0,
                    Goal = 1,
                    TargetItems = [new MissionItemRef { ItemId = "small_shuttle", DisplayName = "Ônibus Espacial Pequeno", Quantity = 1, RewardKind = "Target" }]
                }
            ],
            RewardItems =
            [
                new MissionItemRef { ItemId = "hydrazine", DisplayName = "Hidrazina", Quantity = 2, RewardKind = "Item" }
            ],
            CosmeticRewards = ["Paleta EXO Lunar"],
            Prerequisites = [new MissionLinkRef { MissionId = "Sylva_Smelter_02", Title = "Fundição Básica", ChainOrder = 2 }]
        },
        new MissionInfo
        {
            MissionId = "Hack010",
            Title = "Desbloqueio de Portal Inicial",
            Description = "Forneça energia a uma Câmara de Portal na superfície para ativar o primeiro nó planetário.",
            Category = "Mistério",
            ThemeName = "Demo",
            Status = MissionStatus.Completed,
            HasPendingReward = true,
            ByteReward = 1500,
            DeliveryType = "Entrega via Plataforma",
            Objectives =
            [
                new MissionObjectiveInfo
                {
                    Description = "Ativar Câmara de Portal",
                    ObjectiveType = "Ativar Portal",
                    Planet = "Sylva",
                    Progress = 1,
                    Goal = 1,
                    IsComplete = true
                }
            ],
            RewardItems =
            [
                new MissionItemRef { ItemId = "qt_rtg", DisplayName = "QT-RTG", Quantity = 1, RewardKind = "Item" }
            ]
        }
    ];

    private static MissionInfo CloneMission(MissionInfo m) => new()
    {
        MissionId = m.MissionId,
        Title = m.Title,
        Status = m.Status,
        Description = m.Description,
        Category = m.Category,
        ChainId = m.ChainId,
        ChainName = m.ChainName,
        ChainOrder = m.ChainOrder,
        ChainTotal = m.ChainTotal,
        IsEventMission = m.IsEventMission,
        EventName = m.EventName,
        ThemeName = m.ThemeName,
        DeliveryType = m.DeliveryType,
        ReclaimableReward = m.ReclaimableReward,
        HasPendingReward = m.HasPendingReward,
        ByteReward = m.ByteReward,
        KeyItem = m.KeyItem is null ? null : CloneItemRef(m.KeyItem),
        Objectives = m.Objectives.Select(o => new MissionObjectiveInfo
        {
            Description = o.Description,
            Progress = o.Progress,
            Goal = o.Goal,
            IsComplete = o.IsComplete,
            ObjectiveType = o.ObjectiveType,
            TargetItems = o.TargetItems.Select(CloneItemRef).ToList(),
            Planet = o.Planet,
            IsOptional = o.IsOptional,
            IsHidden = o.IsHidden
        }).ToList(),
        RewardItems = m.RewardItems.Select(CloneItemRef).ToList(),
        ResearchRewards = m.ResearchRewards.Select(CloneItemRef).ToList(),
        CosmeticRewards = new List<string>(m.CosmeticRewards),
        Prerequisites = m.Prerequisites.Select(l => new MissionLinkRef { MissionId = l.MissionId, Title = l.Title, ChainOrder = l.ChainOrder }).ToList(),
        NextMissions = m.NextMissions.Select(l => new MissionLinkRef { MissionId = l.MissionId, Title = l.Title, ChainOrder = l.ChainOrder }).ToList(),
        PrerequisitesMet = m.PrerequisitesMet
    };

    private static MissionItemRef CloneItemRef(MissionItemRef r) => new()
    {
        ItemId = r.ItemId,
        AssetPath = r.AssetPath,
        DisplayName = r.DisplayName,
        Quantity = r.Quantity,
        RewardKind = r.RewardKind
    };
}
