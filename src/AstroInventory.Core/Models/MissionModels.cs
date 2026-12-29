using System.Text.Json.Serialization;

namespace AstroInventory.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MissionStatus
{
    Active,
    Completed,
    Available
}

public sealed class MissionItemRef
{
    public string? ItemId { get; set; }
    public string? AssetPath { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public string? RewardKind { get; set; } // "Item" | "Research" | "Cosmetic" | "KeyItem" | "Target"
}

public sealed class MissionLinkRef
{
    public string MissionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int ChainOrder { get; set; }
}

public sealed class MissionChainSummary
{
    public string ChainId { get; set; } = string.Empty;
    public string ChainName { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public int TotalCount { get; set; }
    public int ActiveCount { get; set; }
    public int CompletedCount { get; set; }
    public int AvailableCount { get; set; }
}

public sealed class MissionObjectiveInfo
{
    public string Description { get; set; } = string.Empty;
    public double Progress { get; set; }
    public double Goal { get; set; } = 1.0;
    public bool IsComplete { get; set; }
    public string? ObjectiveType { get; set; }
    public List<MissionItemRef> TargetItems { get; set; } = new();
    public string? Planet { get; set; }
    public bool IsOptional { get; set; }
    public bool IsHidden { get; set; }
}

public sealed class MissionInfo
{
    public string MissionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public MissionStatus Status { get; set; } = MissionStatus.Active;
    public string? Description { get; set; }
    public string? Category { get; set; }
    public string ChainId { get; set; } = "other";
    public string ChainName { get; set; } = "Outras Missões";
    public int ChainOrder { get; set; }
    public int ChainTotal { get; set; }
    public bool IsEventMission { get; set; }
    public string? EventName { get; set; }
    public string? ThemeName { get; set; }
    public string? DeliveryType { get; set; }
    public bool ReclaimableReward { get; set; }
    public bool HasPendingReward { get; set; }
    public int ByteReward { get; set; }
    public MissionItemRef? KeyItem { get; set; }
    public List<MissionObjectiveInfo> Objectives { get; set; } = new();
    public List<MissionItemRef> RewardItems { get; set; } = new();
    public List<MissionItemRef> ResearchRewards { get; set; } = new();
    public List<string> CosmeticRewards { get; set; } = new();
    public List<MissionLinkRef> Prerequisites { get; set; } = new();
    public List<MissionLinkRef> NextMissions { get; set; } = new();
    public bool PrerequisitesMet { get; set; } = true;
}

public sealed class MissionsSnapshot
{
    public OperationMode Mode { get; set; } = OperationMode.Demo;
    public List<MissionInfo> Missions { get; set; } = new();
    public int ActiveCount { get; set; }
    public int CompletedCount { get; set; }
    public int AvailableCount { get; set; }
    public int TotalCount { get; set; }
    public bool CatalogLoaded { get; set; }
    public int CatalogMissionCount { get; set; }
    public List<MissionChainSummary> Chains { get; set; } = new();
    public string? DiagnosticNote { get; set; }
}

public sealed class MissionCatalogEntry
{
    public string MissionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? ThemeName { get; set; }
    public bool IsEventMission { get; set; }
    public int LogPriority { get; set; }
    public int ByteReward { get; set; }
    public string? DeliveryType { get; set; }
    public bool ReclaimableReward { get; set; }
    public MissionItemRef? KeyItem { get; set; }
    public List<MissionObjectiveInfo> Objectives { get; set; } = new();
    public List<MissionItemRef> RewardItems { get; set; } = new();
    public List<MissionItemRef> ResearchRewards { get; set; } = new();
    public List<string> CosmeticRewards { get; set; } = new();
    public List<string> PrerequisiteIds { get; set; } = new();
    public List<string> NextMissionIds { get; set; } = new();
}

public sealed class MissionCatalogDocument
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset CapturedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public string? Source { get; set; }
    public List<MissionCatalogEntry> Missions { get; set; } = new();
}
