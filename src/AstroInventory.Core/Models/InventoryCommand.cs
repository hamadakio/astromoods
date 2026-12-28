namespace AstroInventory.Core.Models;

public sealed class SpawnItemRequest
{
    public string ItemId { get; set; } = string.Empty;
    public string? SlotId { get; set; }
    public SpawnTarget Target { get; set; } = SpawnTarget.FirstFreeSlot;
    public bool FallbackSpawnNearPlayer { get; set; } = true;
    public int? Amount { get; set; }
}

public sealed class SetAmountRequest
{
    public string SlotId { get; set; } = string.Empty;
    public int? Amount { get; set; }
    public double? FillRatio { get; set; }
}

public sealed class ClearBackpackRequest
{
    public bool IncludeAux { get; set; } = true;
    public bool IncludeTerrainTool { get; set; }
}

public sealed class UtilityActionRequest
{
    public UtilityActionType Action { get; set; }
    public int? NumericValue { get; set; }
}

public sealed record CommandResult(
    string CommandId,
    bool Success,
    string Message,
    string? ErrorCode = null);
