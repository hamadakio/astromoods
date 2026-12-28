using AstroInventory.Core.Models;
using AstroInventory.RealtimeBridge.Options;
using AstroInventory.RealtimeBridge.Protocol;

namespace AstroInventory.RealtimeBridge.Ipc;

public sealed class HeartbeatTracker
{
    private readonly object _lock = new();
    private readonly BridgeOptions _options;
    private readonly Func<DateTimeOffset> _utcNow;
    private BridgeHeartbeat? _lastHeartbeat;
    private ConnectionHealth _lastReportedHealth = ConnectionHealth.Disconnected;

    public event EventHandler<BridgeHealthStatus>? HealthChanged;

    public HeartbeatTracker(BridgeOptions options, Func<DateTimeOffset>? utcNow = null)
    {
        _options = options;
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    public BridgeHealthStatus RecordHeartbeat(BridgeHeartbeat heartbeat)
    {
        BridgeHealthStatus status;
        bool changed;
        lock (_lock)
        {
            _lastHeartbeat = heartbeat;
            status = EvaluateCore();
            changed = status.Health != _lastReportedHealth;
            _lastReportedHealth = status.Health;
        }

        if (changed)
        {
            HealthChanged?.Invoke(this, status);
        }

        return status;
    }

    public BridgeHealthStatus Evaluate()
    {
        BridgeHealthStatus status;
        bool changed;
        lock (_lock)
        {
            status = EvaluateCore();
            changed = status.Health != _lastReportedHealth;
            _lastReportedHealth = status.Health;
        }

        if (changed)
        {
            HealthChanged?.Invoke(this, status);
        }

        return status;
    }

    private BridgeHealthStatus EvaluateCore()
    {
        if (_lastHeartbeat is null || _lastHeartbeat.TimestampUnixMs <= 0)
        {
            return new BridgeHealthStatus
            {
                Health = ConnectionHealth.Disconnected,
                IpcDirectory = _options.IpcDirectory,
                Message = "Aguardando mod UE4SS (heartbeat.json ausente)."
            };
        }

        var heartbeatUtc = DateTimeOffset.FromUnixTimeMilliseconds(_lastHeartbeat.TimestampUnixMs);
        var ageSeconds = (_utcNow() - heartbeatUtc).TotalSeconds;
        if (ageSeconds < 0) ageSeconds = 0;

        var health = ageSeconds <= _options.HeartbeatOnlineThresholdSeconds
            ? ConnectionHealth.Connected
            : ageSeconds <= _options.HeartbeatStaleThresholdSeconds
                ? ConnectionHealth.Stale
                : ConnectionHealth.Disconnected;

        var msg = health switch
        {
            ConnectionHealth.Connected => _lastHeartbeat.InGameplay
                ? $"Conectado ao UE4SS v{_lastHeartbeat.ModVersion} (em jogo)."
                : $"Conectado ao UE4SS v{_lastHeartbeat.ModVersion} (menu principal).",
            ConnectionHealth.Stale => $"Sinal UE4SS instável ({ageSeconds:F1}s sem atualização).",
            _ => $"UE4SS desconectado ({ageSeconds:F0}s desde último heartbeat)."
        };

        return new BridgeHealthStatus
        {
            Health = health,
            LastHeartbeatUtc = heartbeatUtc,
            LatencyMs = Math.Round(ageSeconds * 1000, 0),
            ModVersion = _lastHeartbeat.ModVersion,
            Ue4ssApiMode = _lastHeartbeat.Ue4ssApiMode,
            InGameplay = _lastHeartbeat.InGameplay,
            LastProcessedSequence = _lastHeartbeat.LastProcessedSequence,
            IpcDirectory = _options.IpcDirectory,
            Message = msg
        };
    }
}
