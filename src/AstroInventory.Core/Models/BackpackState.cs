namespace AstroInventory.Core.Models;

public sealed class SlotState
{
    public string SlotId { get; set; } = string.Empty;
    public SlotGroup Group { get; set; }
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

    public SlotState Clone() => new()
    {
        SlotId = SlotId,
        Group = Group,
        Index = Index,
        Occupied = Occupied,
        ItemId = ItemId,
        DisplayName = DisplayName,
        BlueprintPath = BlueprintPath,
        ItemTypePath = ItemTypePath,
        StoredSubItemTypePath = StoredSubItemTypePath,
        Amount = Amount,
        MaxAmount = MaxAmount,
        IsStackableOrPartial = IsStackableOrPartial,
        CanisterFillRatio = CanisterFillRatio
    };
}

public sealed class PlayerVitals
{
    public double OxygenRatio { get; set; } = 1.0;
    public double PowerRatio { get; set; } = 1.0;
    public int ResearchBytes { get; set; }

    public PlayerVitals Clone() => new()
    {
        OxygenRatio = OxygenRatio,
        PowerRatio = PowerRatio,
        ResearchBytes = ResearchBytes
    };
}

public sealed class WorldContext
{
    public bool InGameplay { get; set; }
    public string? SaveName { get; set; }
    public bool IsCreativeMode { get; set; }
    public string? PlayerName { get; set; }
    public string? SourcePath { get; set; }

    public WorldContext Clone() => new()
    {
        InGameplay = InGameplay,
        SaveName = SaveName,
        IsCreativeMode = IsCreativeMode,
        PlayerName = PlayerName,
        SourcePath = SourcePath
    };
}

public sealed class BackpackState
{
    public OperationMode Mode { get; set; } = OperationMode.Demo;
    public long SnapshotId { get; set; }
    public DateTimeOffset CapturedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public WorldContext World { get; set; } = new();
    public PlayerVitals Vitals { get; set; } = new();
    public List<SlotState> Slots { get; set; } = SlotDefinitions.CreateEmptySlots();
    public bool HasUnsavedChanges { get; set; }
    public string? DiagnosticNote { get; set; }

    public BackpackState Clone() => new()
    {
        Mode = Mode,
        SnapshotId = SnapshotId,
        CapturedAtUtc = CapturedAtUtc,
        World = World.Clone(),
        Vitals = Vitals.Clone(),
        Slots = Slots.Select(s => s.Clone()).ToList(),
        HasUnsavedChanges = HasUnsavedChanges,
        DiagnosticNote = DiagnosticNote
    };
}
