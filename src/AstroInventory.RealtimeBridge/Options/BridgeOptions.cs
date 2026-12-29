namespace AstroInventory.RealtimeBridge.Options;

public sealed class BridgeOptions
{
    public string IpcDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AstroInventory",
        "ipc");

    public int HeartbeatOnlineThresholdSeconds { get; set; } = 3;
    public int HeartbeatStaleThresholdSeconds { get; set; } = 6;
    public int CommandAckTimeoutMs { get; set; } = 4000;
    public int WatcherDebounceMs { get; set; } = 50;
    public int FallbackPollIntervalMs { get; set; } = 1000;

    public string CommandsFilePath => Path.Combine(IpcDirectory, "commands.json");
    public string StateFilePath => Path.Combine(IpcDirectory, "state.json");
    public string HeartbeatFilePath => Path.Combine(IpcDirectory, "heartbeat.json");
    public string MissionsCatalogFilePath => Path.Combine(IpcDirectory, "missions-catalog.json");
}
