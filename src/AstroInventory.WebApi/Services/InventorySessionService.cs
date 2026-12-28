using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;
using AstroInventory.Core.Services;
using AstroInventory.RealtimeBridge;
using AstroInventory.RealtimeBridge.Protocol;
using AstroInventory.SaveEditor;
using AstroInventory.WebApi.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace AstroInventory.WebApi.Services;

public sealed record SseEvent(string EventName, string JsonPayload);

public sealed record SessionStatusResponse(
    OperationMode ActiveMode,
    BackpackState State,
    BridgeHealthStatus RealtimeHealth,
    string? LoadedSavePath,
    bool HasUnsavedChanges);

public sealed class InventorySessionService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _lock = new();
    private readonly MockInventoryProvider _demoProvider;
    private readonly RealtimeInventoryProvider _realtimeProvider;
    private readonly OfflineSaveInventoryProvider _offlineProvider;
    private readonly IHubContext<InventoryHub> _hub;
    private readonly ConcurrentDictionary<Guid, Channel<SseEvent>> _sseSubscribers = new();
    private OperationMode _activeMode;

    public MockInventoryProvider DemoProvider => _demoProvider;
    public RealtimeInventoryProvider RealtimeProvider => _realtimeProvider;
    public OfflineSaveInventoryProvider OfflineProvider => _offlineProvider;

    public OperationMode ActiveMode
    {
        get { lock (_lock) return _activeMode; }
    }

    public IInventoryProvider ActiveProvider
    {
        get
        {
            lock (_lock)
            {
                return _activeMode switch
                {
                    OperationMode.Realtime => _realtimeProvider,
                    OperationMode.Offline => _offlineProvider,
                    _ => _demoProvider
                };
            }
        }
    }

    public InventorySessionService(
        MockInventoryProvider demoProvider,
        RealtimeInventoryProvider realtimeProvider,
        OfflineSaveInventoryProvider offlineProvider,
        IHubContext<InventoryHub> hub,
        IConfiguration configuration)
    {
        _demoProvider = demoProvider;
        _realtimeProvider = realtimeProvider;
        _offlineProvider = offlineProvider;
        _hub = hub;

        var defaultModeText = configuration["AstroInventory:DefaultMode"];
        _activeMode = Enum.TryParse<OperationMode>(defaultModeText, true, out var parsed)
            ? parsed
            : OperationMode.Demo;

        _demoProvider.StateChanged += (_, state) => OnProviderStateChanged(OperationMode.Demo, state);
        _realtimeProvider.StateChanged += (_, state) => OnProviderStateChanged(OperationMode.Realtime, state);
        _offlineProvider.StateChanged += (_, state) => OnProviderStateChanged(OperationMode.Offline, state);
        _realtimeProvider.HealthChanged += (_, health) => BroadcastEvent("HeartbeatUpdated", health);
    }

    public async Task<SessionStatusResponse> GetSessionStatusAsync(CancellationToken ct = default)
    {
        var provider = ActiveProvider;
        var state = await provider.GetStateAsync(ct);
        return new SessionStatusResponse(
            ActiveMode,
            state,
            _realtimeProvider.GetHealthStatus(),
            _offlineProvider.LoadedSavePath,
            _offlineProvider.HasUnsavedChanges);
    }

    public async Task<SessionStatusResponse> SetModeAsync(OperationMode mode, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _activeMode = mode;
        }

        var status = await GetSessionStatusAsync(ct);
        BroadcastEvent("ModeChanged", status);
        BroadcastEvent("StateUpdated", status.State);
        return status;
    }

    public void NotifyCommandExecuted(CommandResult result) =>
        BroadcastEvent("CommandExecuted", result);

    public (Guid Id, ChannelReader<SseEvent> Reader) SubscribeSse()
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<SseEvent>(new BoundedChannelOptions(64)
        {
            FullMode = BoundedChannelFullMode.DropOldest
        });
        _sseSubscribers[id] = channel;
        return (id, channel.Reader);
    }

    public void UnsubscribeSse(Guid id)
    {
        if (_sseSubscribers.TryRemove(id, out var ch))
        {
            ch.Writer.TryComplete();
        }
    }

    private void OnProviderStateChanged(OperationMode sourceMode, BackpackState state)
    {
        if (sourceMode != ActiveMode) return;
        BroadcastEvent("StateUpdated", state);
    }

    private void BroadcastEvent(string eventName, object payload)
    {
        _ = _hub.Clients.All.SendAsync(eventName, payload);

        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var sseEvent = new SseEvent(eventName, json);
        foreach (var subscriber in _sseSubscribers.Values)
        {
            subscriber.Writer.TryWrite(sseEvent);
        }
    }
}
