using AstroInventory.Core.Models;

namespace AstroInventory.RealtimeBridge.Protocol;

public sealed class BridgeCommandEnvelope
{
    public int SchemaVersion { get; set; } = 1;
    public long Sequence { get; set; }
    public DateTimeOffset SentAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<BridgeCommandItem> Commands { get; set; } = new();
}

public sealed class BridgeCommandItem
{
    public string CommandId { get; set; } = Guid.NewGuid().ToString();
    public string Action { get; set; } = string.Empty;
    public Dictionary<string, object?> Payload { get; set; } = new();
}

public sealed class BridgeStateSnapshot
{
    public int SchemaVersion { get; set; } = 1;
    public long SnapshotId { get; set; }
    public DateTimeOffset CapturedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public BridgeWorldInfo World { get; set; } = new();
    public BridgeVitalsInfo Vitals { get; set; } = new();
    public List<BridgeSlotInfo> Slots { get; set; } = new();
    public List<MissionInfo> Missions { get; set; } = new();
    public BridgeAckEnvelope? LastAck { get; set; }
}

public sealed class BridgeWorldInfo
{
    public bool InGameplay { get; set; }
    public string? SaveName { get; set; }
    public bool IsCreativeMode { get; set; }
    public string? PlayerName { get; set; }
}

public sealed class BridgeVitalsInfo
{
    public double OxygenRatio { get; set; } = 1.0;
    public double PowerRatio { get; set; } = 1.0;
    public int ResearchBytes { get; set; }
}

public sealed class BridgeSlotInfo
{
    public string SlotId { get; set; } = string.Empty;
    public string Group { get; set; } = "Main";
    public int Index { get; set; }
    public bool Occupied { get; set; }
    public string? ItemId { get; set; }
    public string? DisplayName { get; set; }
    public string? BlueprintPath { get; set; }
    public string? ItemTypePath { get; set; }
    public string? StoredSubItemTypePath { get; set; }
    public int Amount { get; set; }
    public int MaxAmount { get; set; } = 1;
    public bool IsStackableOrPartial { get; set; }
    public double? CanisterFillRatio { get; set; }
}

public sealed class BridgeAckEnvelope
{
    public long Sequence { get; set; }
    public List<BridgeCommandResultItem> Results { get; set; } = new();
}

public sealed class BridgeCommandResultItem
{
    public string CommandId { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? ErrorCode { get; set; }
}

public sealed class BridgeHeartbeat
{
    public int SchemaVersion { get; set; } = 1;
    public string ModVersion { get; set; } = "0.1.0";
    public string? Ue4ssApiMode { get; set; }
    public long TimestampUnixMs { get; set; }
    public bool InGameplay { get; set; }
    public int? GamePid { get; set; }
    public long LastProcessedSequence { get; set; }
}

public sealed class BridgeHealthStatus
{
    public ConnectionHealth Health { get; set; } = ConnectionHealth.Disconnected;
    public DateTimeOffset? LastHeartbeatUtc { get; set; }
    public double? LatencyMs { get; set; }
    public string? ModVersion { get; set; }
    public string? Ue4ssApiMode { get; set; }
    public bool InGameplay { get; set; }
    public long LastProcessedSequence { get; set; }
    public string IpcDirectory { get; set; } = string.Empty;
    public string Message { get; set; } = "Aguardando mod UE4SS...";
}
