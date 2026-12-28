using AstroInventory.Core.Models;
using AstroInventory.Core.Services;
using AstroInventory.RealtimeBridge.Ipc;
using AstroInventory.RealtimeBridge.Options;
using AstroInventory.RealtimeBridge.Protocol;

namespace AstroInventory.RealtimeBridge.Tests;

public sealed class RealtimeBridgeTests : IDisposable
{
    private readonly string _ipcDir = Path.Combine(Path.GetTempPath(), $"astro_ipc_{Guid.NewGuid():N}");

    [Fact]
    public async Task AtomicJsonFileStore_RoundTripsCleanly()
    {
        var path = Path.Combine(_ipcDir, "test.json");
        var hb = new BridgeHeartbeat
        {
            ModVersion = "0.1.0",
            TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            InGameplay = true,
            LastProcessedSequence = 7
        };

        await AtomicJsonFileStore.WriteAtomicAsync(path, hb);
        var loaded = await AtomicJsonFileStore.ReadWithRetryAsync<BridgeHeartbeat>(path);

        Assert.NotNull(loaded);
        Assert.Equal(7, loaded.LastProcessedSequence);
        Assert.True(loaded.InGameplay);
    }

    [Fact]
    public void HeartbeatTracker_EvaluatesConnectedStaleAndDisconnected()
    {
        var now = DateTimeOffset.UtcNow;
        var opts = new BridgeOptions
        {
            IpcDirectory = _ipcDir,
            HeartbeatOnlineThresholdSeconds = 3,
            HeartbeatStaleThresholdSeconds = 6
        };
        var tracker = new HeartbeatTracker(opts, () => now);

        Assert.Equal(ConnectionHealth.Disconnected, tracker.Evaluate().Health);

        var ok = tracker.RecordHeartbeat(new BridgeHeartbeat
        {
            TimestampUnixMs = now.AddSeconds(-1).ToUnixTimeMilliseconds(),
            InGameplay = true
        });
        Assert.Equal(ConnectionHealth.Connected, ok.Health);

        var stale = tracker.RecordHeartbeat(new BridgeHeartbeat
        {
            TimestampUnixMs = now.AddSeconds(-4).ToUnixTimeMilliseconds(),
            InGameplay = true
        });
        Assert.Equal(ConnectionHealth.Stale, stale.Health);

        var dead = tracker.RecordHeartbeat(new BridgeHeartbeat
        {
            TimestampUnixMs = now.AddSeconds(-10).ToUnixTimeMilliseconds(),
            InGameplay = true
        });
        Assert.Equal(ConnectionHealth.Disconnected, dead.Health);
    }

    [Fact]
    public async Task RealtimeProvider_SendsCommand_AndReceivesAckFromSimulatedLua()
    {
        Directory.CreateDirectory(_ipcDir);
        var opts = new BridgeOptions
        {
            IpcDirectory = _ipcDir,
            CommandAckTimeoutMs = 3000,
            WatcherDebounceMs = 20,
            FallbackPollIntervalMs = 250
        };
        var catalog = new ItemCatalogService();
        using var provider = new RealtimeInventoryProvider(opts, catalog);

        // Simulated UE4SS Lua watcher responding to commands.json
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var luaTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                if (File.Exists(opts.CommandsFilePath))
                {
                    var env = await AtomicJsonFileStore.ReadWithRetryAsync<BridgeCommandEnvelope>(opts.CommandsFilePath, cts.Token);
                    if (env is not null && env.Commands.Count > 0)
                    {
                        var cmd = env.Commands[0];
                        var snap = new BridgeStateSnapshot
                        {
                            SnapshotId = 10,
                            World = new BridgeWorldInfo { InGameplay = true, SaveName = "SYLVA_LIVE" },
                            Vitals = new BridgeVitalsInfo { OxygenRatio = 0.75, PowerRatio = 1.0, ResearchBytes = 4200 },
                            Slots =
                            [
                                new BridgeSlotInfo
                                {
                                    SlotId = "main_2",
                                    Group = "Main",
                                    Index = 2,
                                    Occupied = true,
                                    ItemId = "hydrazine",
                                    DisplayName = "Hidrazina",
                                    Amount = 1000,
                                    MaxAmount = 1000,
                                    IsStackableOrPartial = true
                                }
                            ],
                            LastAck = new BridgeAckEnvelope
                            {
                                Sequence = env.Sequence,
                                Results =
                                [
                                    new BridgeCommandResultItem
                                    {
                                        CommandId = cmd.CommandId,
                                        Success = true,
                                        Message = "Spawned Hydrazine into main_2"
                                    }
                                ]
                            }
                        };
                        await AtomicJsonFileStore.WriteAtomicAsync(opts.StateFilePath, snap, cts.Token);
                        break;
                    }
                }
                await Task.Delay(30, cts.Token);
            }
        }, cts.Token);

        var result = await provider.SpawnItemAsync(new SpawnItemRequest
        {
            ItemId = "hydrazine",
            Target = SpawnTarget.BackpackSlot,
            SlotId = "main_2",
            Amount = 1000
        });

        await luaTask;

        Assert.True(result.Success);
        Assert.Contains("Hydrazine", result.Message);

        var state = await provider.GetStateAsync();
        Assert.Equal("SYLVA_LIVE", state.World.SaveName);
        Assert.Equal(4200, state.Vitals.ResearchBytes);
        Assert.Equal("hydrazine", state.Slots.Single(s => s.SlotId == "main_2").ItemId);
    }

    [Fact]
    public async Task RealtimeProvider_IgnoresStaleHigherSequenceAck()
    {
        Directory.CreateDirectory(_ipcDir);
        var opts = new BridgeOptions
        {
            IpcDirectory = _ipcDir,
            CommandAckTimeoutMs = 2500,
            WatcherDebounceMs = 20,
            FallbackPollIntervalMs = 200
        };
        var catalog = new ItemCatalogService();

        // Pre-write a stale state.json with a huge sequence and NOT_IN_GAMEPLAY error
        await AtomicJsonFileStore.WriteAtomicAsync(opts.StateFilePath, new BridgeStateSnapshot
        {
            SnapshotId = 1,
            World = new BridgeWorldInfo { InGameplay = true },
            LastAck = new BridgeAckEnvelope
            {
                Sequence = 9999999999999L,
                Results =
                [
                    new BridgeCommandResultItem
                    {
                        CommandId = "old-cmd",
                        Success = false,
                        Message = "Aguardando carregamento",
                        ErrorCode = "NOT_IN_GAMEPLAY"
                    }
                ]
            }
        });

        using var provider = new RealtimeInventoryProvider(opts, catalog);
        await Task.Delay(120); // allow initial disk read to observe stale sequence

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var luaTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                if (File.Exists(opts.CommandsFilePath))
                {
                    var env = await AtomicJsonFileStore.ReadWithRetryAsync<BridgeCommandEnvelope>(opts.CommandsFilePath, cts.Token);
                    if (env is not null && env.Sequence > 9999999999999L && env.Commands.Count > 0)
                    {
                        var cmd = env.Commands[0];
                        await AtomicJsonFileStore.WriteAtomicAsync(opts.StateFilePath, new BridgeStateSnapshot
                        {
                            SnapshotId = 2,
                            World = new BridgeWorldInfo { InGameplay = true },
                            LastAck = new BridgeAckEnvelope
                            {
                                Sequence = env.Sequence,
                                Results =
                                [
                                    new BridgeCommandResultItem
                                    {
                                        CommandId = cmd.CommandId,
                                        Success = true,
                                        Message = "Spawn ok!"
                                    }
                                ]
                            }
                        }, cts.Token);
                        break;
                    }
                }
                await Task.Delay(25, cts.Token);
            }
        }, cts.Token);

        var res = await provider.SpawnItemAsync(new SpawnItemRequest { ItemId = "compound", Target = SpawnTarget.FirstFreeSlot });
        await luaTask;

        Assert.True(res.Success);
        Assert.Equal("Spawn ok!", res.Message);
    }

    public void Dispose()
    {
        if (Directory.Exists(_ipcDir))
            Directory.Delete(_ipcDir, recursive: true);
    }
}
