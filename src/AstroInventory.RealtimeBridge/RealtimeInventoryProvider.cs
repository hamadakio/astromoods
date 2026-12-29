using System.Collections.Concurrent;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;
using AstroInventory.Core.Services;
using AstroInventory.RealtimeBridge.Ipc;
using AstroInventory.RealtimeBridge.Options;
using AstroInventory.RealtimeBridge.Protocol;

namespace AstroInventory.RealtimeBridge;

public sealed class RealtimeInventoryProvider : IInventoryProvider, IMissionProvider, IDisposable
{
    private readonly BridgeOptions _options;
    private readonly IItemCatalogService _catalog;
    private readonly IMissionCatalogService _missionCatalog;
    private readonly IpcDirectoryWatcher _watcher;
    private readonly HeartbeatTracker _heartbeatTracker;
    private readonly Timer _healthCheckTimer;
    private readonly SemaphoreSlim _commandLock = new(1, 1);
    private readonly ConcurrentDictionary<long, TaskCompletionSource<BridgeAckEnvelope>> _pendingAcks = new();
    private long _sequence = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private BackpackState _currentState;
    private MissionsSnapshot _rawMissions;
    private MissionsSnapshot _currentMissions;
    private readonly object _stateLock = new();
    private bool _disposed;

    public OperationMode Mode => OperationMode.Realtime;
    public event EventHandler<BackpackState>? StateChanged;
    public event EventHandler<BridgeHealthStatus>? HealthChanged;

    public BridgeOptions Options => _options;

    public RealtimeInventoryProvider(BridgeOptions options, IItemCatalogService catalog, IMissionCatalogService? missionCatalog = null)
    {
        _options = options;
        _catalog = catalog;
        _missionCatalog = missionCatalog ?? new MissionCatalogService(catalog);
        _heartbeatTracker = new HeartbeatTracker(_options);
        _heartbeatTracker.HealthChanged += (_, status) => HealthChanged?.Invoke(this, status);

        _currentState = new BackpackState
        {
            Mode = OperationMode.Realtime,
            World = new WorldContext { InGameplay = false },
            Slots = SlotDefinitions.CreateEmptySlots(),
            DiagnosticNote = $"Aguardando mod UE4SS em '{_options.IpcDirectory}'."
        };
        _rawMissions = new MissionsSnapshot
        {
            Mode = OperationMode.Realtime,
            DiagnosticNote = "Aguardando lista de missões do UE4SS..."
        };
        _currentMissions = _missionCatalog.EnrichSnapshot(_rawMissions, includeCatalogAvailable: _missionCatalog.HasLiveGameCatalog);

        _watcher = new IpcDirectoryWatcher(_options);
        _watcher.StateFileChanged += async (_, _) => await RefreshStateFromDiskAsync();
        _watcher.HeartbeatFileChanged += async (_, _) => await RefreshHeartbeatFromDiskAsync();
        _watcher.MissionsCatalogFileChanged += async (_, _) => await RefreshMissionsCatalogFromDiskAsync();

        _healthCheckTimer = new Timer(_ => _heartbeatTracker.Evaluate(), null, 1500, 1500);

        // Initial non-blocking read if files already exist
        _ = Task.Run(async () =>
        {
            await RefreshMissionsCatalogFromDiskAsync();
            await RefreshHeartbeatFromDiskAsync();
            await RefreshStateFromDiskAsync();
        });
    }

    public BridgeHealthStatus GetHealthStatus() => _heartbeatTracker.Evaluate();

    public Task<BackpackState> GetStateAsync(CancellationToken ct = default)
    {
        lock (_stateLock)
        {
            return Task.FromResult(_currentState.Clone());
        }
    }

    public async Task<CommandResult> SpawnItemAsync(SpawnItemRequest request, CancellationToken ct = default)
    {
        var item = _catalog.GetById(request.ItemId);
        if (item is null)
        {
            return new CommandResult(Guid.NewGuid().ToString(), false, $"Item '{request.ItemId}' não encontrado no catálogo.", "ITEM_NOT_FOUND");
        }

        var effectiveTarget = item.Tier >= 2 ? SpawnTarget.NearPlayer : request.Target;
        var targetSlot = effectiveTarget == SpawnTarget.BackpackSlot ? request.SlotId : null;
        var amount = request.Amount.HasValue
            ? Math.Clamp(request.Amount.Value, 0, Math.Max(1, item.MaxAmount))
            : item.DefaultAmount;

        var cmd = new BridgeCommandItem
        {
            Action = "SpawnItem",
            Payload = new Dictionary<string, object?>
            {
                ["itemId"] = item.Id,
                ["displayName"] = item.NamePt,
                ["blueprintPath"] = item.BlueprintPath,
                ["itemTypePath"] = item.ItemTypePath,
                ["tier"] = item.Tier,
                ["target"] = effectiveTarget.ToString(),
                ["slotId"] = targetSlot,
                ["fallbackSpawnNearPlayer"] = request.FallbackSpawnNearPlayer,
                ["amount"] = amount
            }
        };

        return await SendCommandAsync(cmd, ct);
    }

    public Task<CommandResult> RemoveSlotItemAsync(string slotId, CancellationToken ct = default)
    {
        var cmd = new BridgeCommandItem
        {
            Action = "RemoveSlotItem",
            Payload = new Dictionary<string, object?> { ["slotId"] = slotId }
        };
        return SendCommandAsync(cmd, ct);
    }

    public Task<CommandResult> ClearBackpackAsync(ClearBackpackRequest request, CancellationToken ct = default)
    {
        var cmd = new BridgeCommandItem
        {
            Action = "ClearBackpack",
            Payload = new Dictionary<string, object?>
            {
                ["includeAux"] = request.IncludeAux,
                ["includeTerrainTool"] = request.IncludeTerrainTool
            }
        };
        return SendCommandAsync(cmd, ct);
    }

    public Task<CommandResult> SetItemAmountAsync(SetAmountRequest request, CancellationToken ct = default)
    {
        var cmd = new BridgeCommandItem
        {
            Action = "SetItemAmount",
            Payload = new Dictionary<string, object?>
            {
                ["slotId"] = request.SlotId,
                ["amount"] = request.Amount,
                ["fillRatio"] = request.FillRatio
            }
        };
        return SendCommandAsync(cmd, ct);
    }

    public Task<CommandResult> ApplyKitAsync(KitPreset preset, CancellationToken ct = default)
    {
        var entries = new List<Dictionary<string, object?>>();
        foreach (var e in preset.Entries)
        {
            var item = _catalog.GetById(e.ItemId);
            if (item is null) continue;

            entries.Add(new Dictionary<string, object?>
            {
                ["slotId"] = e.SlotId,
                ["itemId"] = item.Id,
                ["blueprintPath"] = item.BlueprintPath,
                ["itemTypePath"] = item.ItemTypePath,
                ["amount"] = e.Amount ?? item.DefaultAmount
            });
        }

        var cmd = new BridgeCommandItem
        {
            Action = "ApplyKit",
            Payload = new Dictionary<string, object?>
            {
                ["presetId"] = preset.Id,
                ["name"] = preset.Name,
                ["clearBeforeApply"] = preset.ClearBeforeApply,
                ["entries"] = entries
            }
        };

        return SendCommandAsync(cmd, ct);
    }

    public Task<CommandResult> ExecuteUtilityAsync(UtilityActionRequest request, CancellationToken ct = default)
    {
        var cmd = new BridgeCommandItem
        {
            Action = "UtilityAction",
            Payload = new Dictionary<string, object?>
            {
                ["utilityType"] = request.Action.ToString(),
                ["numericValue"] = request.NumericValue
            }
        };
        return SendCommandAsync(cmd, ct);
    }

    public Task<CommandResult> RequestRefreshAsync(CancellationToken ct = default)
    {
        var cmd = new BridgeCommandItem
        {
            Action = "RefreshState",
            Payload = new Dictionary<string, object?>()
        };
        return SendCommandAsync(cmd, ct);
    }

    // --- IMissionProvider ---
    public Task<MissionsSnapshot> GetMissionsAsync(CancellationToken ct = default)
    {
        lock (_stateLock)
        {
            return Task.FromResult(_currentMissions);
        }
    }

    public Task<CommandResult> CompleteMissionAsync(string missionId, CancellationToken ct = default) =>
        SendCommandAsync(new BridgeCommandItem
        {
            Action = "CompleteMission",
            Payload = new Dictionary<string, object?> { ["missionId"] = missionId }
        }, ct);

    public Task<CommandResult> ActivateMissionAsync(string missionId, CancellationToken ct = default) =>
        SendCommandAsync(new BridgeCommandItem
        {
            Action = "ActivateMission",
            Payload = new Dictionary<string, object?> { ["missionId"] = missionId }
        }, ct);

    public Task<CommandResult> ClaimMissionRewardAsync(string missionId, CancellationToken ct = default) =>
        SendCommandAsync(new BridgeCommandItem
        {
            Action = "ClaimMissionReward",
            Payload = new Dictionary<string, object?> { ["missionId"] = missionId }
        }, ct);

    public Task<CommandResult> CompleteAllMissionsAsync(CancellationToken ct = default) =>
        SendCommandAsync(new BridgeCommandItem
        {
            Action = "CompleteAllMissions",
            Payload = new Dictionary<string, object?>()
        }, ct);

    // --- Recursive Assembly Spawning ---
    public Task<CommandResult> SpawnAssemblyAsync(AssemblyBlueprint blueprint, CancellationToken ct = default)
    {
        var resolvedRoot = ResolveAssemblyNode(blueprint.Root);
        if (resolvedRoot is null)
        {
            return Task.FromResult(new CommandResult(
                Guid.NewGuid().ToString(),
                false,
                $"Item raiz '{blueprint.Root.ItemId}' não encontrado no catálogo.",
                "ROOT_ITEM_NOT_FOUND"));
        }

        return SendCommandAsync(new BridgeCommandItem
        {
            Action = "SpawnAssembly",
            Payload = new Dictionary<string, object?>
            {
                ["assemblyId"] = blueprint.Id,
                ["name"] = blueprint.Name,
                ["root"] = resolvedRoot
            }
        }, ct);
    }

    private Dictionary<string, object?>? ResolveAssemblyNode(AssemblyNode node)
    {
        var item = _catalog.GetById(node.ItemId);
        if (item is null) return null;

        var fillItem = !string.IsNullOrWhiteSpace(node.FillAllSubslotsWithItemId)
            ? _catalog.GetById(node.FillAllSubslotsWithItemId)
            : null;

        var resolvedChildren = new List<Dictionary<string, object?>>();
        foreach (var child in node.Children ?? new())
        {
            var r = ResolveAssemblyNode(child);
            if (r is not null) resolvedChildren.Add(r);
        }

        return new Dictionary<string, object?>
        {
            ["itemId"] = item.Id,
            ["displayName"] = item.NamePt,
            ["itemTypePath"] = item.ItemTypePath,
            ["blueprintPath"] = item.BlueprintPath,
            ["tier"] = item.Tier,
            ["slotName"] = node.SlotName,
            ["fillAllSubslotsWithItemTypePath"] = fillItem?.ItemTypePath,
            ["fillAllSubslotsWithBlueprintPath"] = fillItem?.BlueprintPath,
            ["children"] = resolvedChildren
        };
    }

    private async Task<CommandResult> SendCommandAsync(BridgeCommandItem command, CancellationToken ct)
    {
        var seq = Interlocked.Increment(ref _sequence);
        var tcs = new TaskCompletionSource<BridgeAckEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingAcks[seq] = tcs;

        try
        {
            await _commandLock.WaitAsync(ct);
            try
            {
                var envelope = new BridgeCommandEnvelope
                {
                    SchemaVersion = 1,
                    Sequence = seq,
                    SentAtUtc = DateTimeOffset.UtcNow,
                    Commands = new List<BridgeCommandItem> { command }
                };
                await AtomicJsonFileStore.WriteAtomicAsync(_options.CommandsFilePath, envelope, ct);
            }
            finally
            {
                _commandLock.Release();
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_options.CommandAckTimeoutMs);

            using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled(timeoutCts.Token));
            var ack = await tcs.Task;
            var result = ack.Results.FirstOrDefault(r => string.Equals(r.CommandId, command.CommandId, StringComparison.OrdinalIgnoreCase))
                ?? ack.Results.FirstOrDefault();

            if (result is null)
            {
                return new CommandResult(command.CommandId, true, $"Comando #{seq} reconhecido pelo UE4SS.");
            }

            return new CommandResult(result.CommandId, result.Success, result.Message, result.ErrorCode);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var health = _heartbeatTracker.Evaluate();
            var reason = health.Health == ConnectionHealth.Connected
                ? $"Timeout ({_options.CommandAckTimeoutMs}ms) aguardando confirmação do mod UE4SS para comando #{seq}."
                : $"Mod UE4SS não respondeu ({health.Message}). Comando #{seq} gravado em commands.json.";
            return new CommandResult(command.CommandId, false, reason, "ACK_TIMEOUT");
        }
        catch (Exception ex)
        {
            return new CommandResult(command.CommandId, false, $"Erro ao enviar comando IPC: {ex.Message}", "IPC_ERROR");
        }
        finally
        {
            _pendingAcks.TryRemove(seq, out _);
        }
    }

    public async Task RefreshStateFromDiskAsync(CancellationToken ct = default)
    {
        if (_disposed) return;

        var snapshot = await AtomicJsonFileStore.ReadWithRetryAsync<BridgeStateSnapshot>(_options.StateFilePath, ct);
        if (snapshot is null) return;

        var mapped = MapSnapshot(snapshot);
        var missionsList = snapshot.Missions ?? new List<MissionInfo>();
        var rawMissionsSnap = new MissionsSnapshot
        {
            Mode = OperationMode.Realtime,
            Missions = missionsList,
            ActiveCount = missionsList.Count(m => m.Status == MissionStatus.Active),
            CompletedCount = missionsList.Count(m => m.Status == MissionStatus.Completed),
            AvailableCount = missionsList.Count(m => m.Status == MissionStatus.Available),
            TotalCount = missionsList.Count,
            DiagnosticNote = snapshot.World.InGameplay
                ? (_missionCatalog.HasLiveGameCatalog
                    ? $"Sincronizado em tempo real via UE4SS • Catálogo completo ({_missionCatalog.Count} missões)."
                    : "Sincronizado via UE4SS • Pressione 'Atualizar' ou Ctrl+R no jogo para importar descrições e recompensas.")
                : "Entre em um save no Astroneer para gerenciar missões em tempo real."
        };
        var includeAvailable = snapshot.World.InGameplay || _missionCatalog.HasLiveGameCatalog;
        var enrichedMissions = _missionCatalog.EnrichSnapshot(rawMissionsSnap, includeCatalogAvailable: includeAvailable);
        lock (_stateLock)
        {
            _currentState = mapped;
            _rawMissions = rawMissionsSnap;
            _currentMissions = enrichedMissions;
        }

        if (snapshot.LastAck is not null)
        {
            AdvanceSequencePast(snapshot.LastAck.Sequence);

            if (_pendingAcks.TryRemove(snapshot.LastAck.Sequence, out var tcs))
            {
                tcs.TrySetResult(snapshot.LastAck);
            }
        }

        StateChanged?.Invoke(this, mapped.Clone());
    }

    public async Task RefreshMissionsCatalogFromDiskAsync(CancellationToken ct = default)
    {
        if (_disposed) return;

        var doc = await AtomicJsonFileStore.ReadWithRetryAsync<MissionCatalogDocument>(_options.MissionsCatalogFilePath, ct);
        if (doc is null || doc.Missions.Count == 0) return;

        _missionCatalog.UpdateFromLiveCatalog(doc);

        BackpackState notifyState;
        lock (_stateLock)
        {
            _currentMissions = _missionCatalog.EnrichSnapshot(_rawMissions, includeCatalogAvailable: true);
            notifyState = _currentState.Clone();
        }

        StateChanged?.Invoke(this, notifyState);
    }

    public async Task RefreshHeartbeatFromDiskAsync(CancellationToken ct = default)
    {
        if (_disposed) return;

        var hb = await AtomicJsonFileStore.ReadWithRetryAsync<BridgeHeartbeat>(_options.HeartbeatFilePath, ct);
        if (hb is null) return;

        AdvanceSequencePast(hb.LastProcessedSequence);
        var status = _heartbeatTracker.RecordHeartbeat(hb);
        HealthChanged?.Invoke(this, status);
    }

    private void AdvanceSequencePast(long observedSequence)
    {
        if (observedSequence <= 0) return;
        while (true)
        {
            var current = Interlocked.Read(ref _sequence);
            if (observedSequence < current) return;
            if (Interlocked.CompareExchange(ref _sequence, observedSequence + 1, current) == current)
            {
                return;
            }
        }
    }

    private BackpackState MapSnapshot(BridgeStateSnapshot snap)
    {
        var slots = SlotDefinitions.CreateEmptySlots();
        foreach (var raw in snap.Slots)
        {
            var slot = slots.FirstOrDefault(s => string.Equals(s.SlotId, raw.SlotId, StringComparison.OrdinalIgnoreCase));
            if (slot is null) continue;

            var catalogItem = _catalog.FindByAssetPath(raw.ItemTypePath)
                ?? _catalog.FindByAssetPath(raw.BlueprintPath)
                ?? (!string.IsNullOrWhiteSpace(raw.ItemId) ? _catalog.GetById(raw.ItemId) : null);

            var displayName = raw.DisplayName ?? catalogItem?.NamePt ?? raw.ItemId;
            if (catalogItem is not null)
            {
                displayName = catalogItem.NamePt;
                if (!string.IsNullOrWhiteSpace(raw.StoredSubItemTypePath))
                {
                    var subItem = _catalog.FindByAssetPath(raw.StoredSubItemTypePath);
                    var subName = subItem?.NamePt ?? ExtractShortAssetName(raw.StoredSubItemTypePath);
                    if (catalogItem.Id == "small_canister")
                    {
                        displayName = $"Recipiente ({subName})";
                    }
                    else if (!string.IsNullOrWhiteSpace(subName))
                    {
                        displayName = $"{catalogItem.NamePt} ({subName})";
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(raw.StoredSubItemTypePath) &&
                     (raw.BlueprintPath?.Contains("PackagedItem", StringComparison.OrdinalIgnoreCase) == true))
            {
                var subItem = _catalog.FindByAssetPath(raw.StoredSubItemTypePath);
                var subName = subItem?.NamePt ?? ExtractShortAssetName(raw.StoredSubItemTypePath);
                displayName = $"Empacotado ({subName})";
            }

            slot.Occupied = raw.Occupied;
            slot.ItemId = raw.ItemId ?? catalogItem?.Id;
            slot.DisplayName = displayName;
            slot.BlueprintPath = raw.BlueprintPath ?? catalogItem?.BlueprintPath;
            slot.ItemTypePath = raw.ItemTypePath ?? catalogItem?.ItemTypePath;
            slot.StoredSubItemTypePath = raw.StoredSubItemTypePath;
            slot.Amount = raw.Amount;
            slot.MaxAmount = raw.MaxAmount > 0 ? raw.MaxAmount : (raw.IsStackableOrPartial ? 100 : 1);
            slot.IsStackableOrPartial = raw.IsStackableOrPartial;
            slot.CanisterFillRatio = raw.CanisterFillRatio;
        }

        return new BackpackState
        {
            Mode = OperationMode.Realtime,
            SnapshotId = snap.SnapshotId,
            CapturedAtUtc = snap.CapturedAtUtc,
            World = new WorldContext
            {
                InGameplay = snap.World.InGameplay,
                SaveName = snap.World.SaveName,
                IsCreativeMode = snap.World.IsCreativeMode,
                PlayerName = snap.World.PlayerName,
                SourcePath = _options.StateFilePath
            },
            Vitals = new PlayerVitals
            {
                OxygenRatio = Math.Clamp(snap.Vitals.OxygenRatio, 0.0, 1.0),
                PowerRatio = Math.Clamp(snap.Vitals.PowerRatio, 0.0, 1.0),
                ResearchBytes = snap.Vitals.ResearchBytes
            },
            Slots = slots,
            DiagnosticNote = snap.World.InGameplay
                ? $"Sincronizado via UE4SS (snapshot #{snap.SnapshotId})"
                : "UE4SS conectado — entre em um mundo para ler a mochila."
        };
    }

    private static string ExtractShortAssetName(string path)
    {
        var dot = path.LastIndexOf('.');
        var shortName = dot >= 0 && dot < path.Length - 1 ? path[(dot + 1)..] : path;
        if (shortName.EndsWith("_C", StringComparison.OrdinalIgnoreCase))
            shortName = shortName[..^2];
        if (shortName.EndsWith("_IT", StringComparison.OrdinalIgnoreCase))
            shortName = shortName[..^3];
        if (string.Equals(shortName, "Sediment", StringComparison.OrdinalIgnoreCase))
            return "Solo";
        return shortName.Replace('_', ' ');
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _watcher.Dispose();
        _healthCheckTimer.Dispose();
        _commandLock.Dispose();
        foreach (var kv in _pendingAcks)
        {
            kv.Value.TrySetCanceled();
        }
        _pendingAcks.Clear();
    }
}
