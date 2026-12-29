using AstroInventory.RealtimeBridge.Options;

namespace AstroInventory.RealtimeBridge.Ipc;

public sealed class IpcDirectoryWatcher : IDisposable
{
    private readonly BridgeOptions _options;
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _pollTimer;
    private Timer? _stateDebounce;
    private Timer? _heartbeatDebounce;
    private Timer? _missionsCatalogDebounce;
    private DateTime _lastStateWriteUtc = DateTime.MinValue;
    private DateTime _lastHeartbeatWriteUtc = DateTime.MinValue;
    private DateTime _lastMissionsCatalogWriteUtc = DateTime.MinValue;
    private bool _disposed;

    public event EventHandler? StateFileChanged;
    public event EventHandler? HeartbeatFileChanged;
    public event EventHandler? MissionsCatalogFileChanged;

    public IpcDirectoryWatcher(BridgeOptions options)
    {
        _options = options;
        Directory.CreateDirectory(_options.IpcDirectory);

        _watcher = new FileSystemWatcher(_options.IpcDirectory, "*.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.Size,
            IncludeSubdirectories = false,
            EnableRaisingEvents = true
        };

        _watcher.Changed += OnFsEvent;
        _watcher.Created += OnFsEvent;
        _watcher.Renamed += OnFsRenamed;

        var pollMs = Math.Max(250, _options.FallbackPollIntervalMs);
        _pollTimer = new Timer(_ => CheckFallbackPoll(), null, pollMs, pollMs);
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e) => HandlePath(e.FullPath);

    private void OnFsRenamed(object sender, RenamedEventArgs e) => HandlePath(e.FullPath);

    private void HandlePath(string fullPath)
    {
        if (_disposed) return;

        var fileName = Path.GetFileName(fullPath);
        if (string.Equals(fileName, "state.json", StringComparison.OrdinalIgnoreCase))
        {
            ScheduleStateNotification();
        }
        else if (string.Equals(fileName, "heartbeat.json", StringComparison.OrdinalIgnoreCase))
        {
            ScheduleHeartbeatNotification();
        }
        else if (string.Equals(fileName, "missions-catalog.json", StringComparison.OrdinalIgnoreCase))
        {
            ScheduleMissionsCatalogNotification();
        }
    }

    private void ScheduleStateNotification()
    {
        var delay = Math.Max(10, _options.WatcherDebounceMs);
        if (_stateDebounce is null)
        {
            _stateDebounce = new Timer(_ => RaiseStateChanged(), null, delay, Timeout.Infinite);
        }
        else
        {
            try { _stateDebounce.Change(delay, Timeout.Infinite); } catch (ObjectDisposedException) { }
        }
    }

    private void ScheduleHeartbeatNotification()
    {
        var delay = Math.Max(10, _options.WatcherDebounceMs);
        if (_heartbeatDebounce is null)
        {
            _heartbeatDebounce = new Timer(_ => RaiseHeartbeatChanged(), null, delay, Timeout.Infinite);
        }
        else
        {
            try { _heartbeatDebounce.Change(delay, Timeout.Infinite); } catch (ObjectDisposedException) { }
        }
    }

    private void ScheduleMissionsCatalogNotification()
    {
        var delay = Math.Max(10, _options.WatcherDebounceMs);
        if (_missionsCatalogDebounce is null)
        {
            _missionsCatalogDebounce = new Timer(_ => RaiseMissionsCatalogChanged(), null, delay, Timeout.Infinite);
        }
        else
        {
            try { _missionsCatalogDebounce.Change(delay, Timeout.Infinite); } catch (ObjectDisposedException) { }
        }
    }

    private void RaiseStateChanged()
    {
        if (_disposed) return;
        UpdateTimestamp(_options.StateFilePath, ref _lastStateWriteUtc);
        StateFileChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseHeartbeatChanged()
    {
        if (_disposed) return;
        UpdateTimestamp(_options.HeartbeatFilePath, ref _lastHeartbeatWriteUtc);
        HeartbeatFileChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseMissionsCatalogChanged()
    {
        if (_disposed) return;
        UpdateTimestamp(_options.MissionsCatalogFilePath, ref _lastMissionsCatalogWriteUtc);
        MissionsCatalogFileChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CheckFallbackPoll()
    {
        if (_disposed) return;

        if (HasFileChanged(_options.StateFilePath, ref _lastStateWriteUtc))
        {
            StateFileChanged?.Invoke(this, EventArgs.Empty);
        }

        if (HasFileChanged(_options.HeartbeatFilePath, ref _lastHeartbeatWriteUtc))
        {
            HeartbeatFileChanged?.Invoke(this, EventArgs.Empty);
        }

        if (HasFileChanged(_options.MissionsCatalogFilePath, ref _lastMissionsCatalogWriteUtc))
        {
            MissionsCatalogFileChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool HasFileChanged(string path, ref DateTime lastUtc)
    {
        try
        {
            if (!File.Exists(path)) return false;
            var writeUtc = File.GetLastWriteTimeUtc(path);
            if (writeUtc > lastUtc)
            {
                lastUtc = writeUtc;
                return true;
            }
        }
        catch
        {
            // Ignore transient FS errors during poll
        }

        return false;
    }

    private static void UpdateTimestamp(string path, ref DateTime lastUtc)
    {
        try
        {
            if (File.Exists(path))
            {
                lastUtc = File.GetLastWriteTimeUtc(path);
            }
        }
        catch
        {
            // Ignore transient FS errors
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _watcher.EnableRaisingEvents = false;
        _watcher.Changed -= OnFsEvent;
        _watcher.Created -= OnFsEvent;
        _watcher.Renamed -= OnFsRenamed;
        _watcher.Dispose();
        _pollTimer.Dispose();
        _stateDebounce?.Dispose();
        _heartbeatDebounce?.Dispose();
        _missionsCatalogDebounce?.Dispose();
    }
}
