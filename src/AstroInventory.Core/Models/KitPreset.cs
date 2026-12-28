namespace AstroInventory.Core.Models;

public sealed class KitSlotEntry
{
    public string SlotId { get; set; } = string.Empty;
    public string ItemId { get; set; } = string.Empty;
    public int? Amount { get; set; }
}

public sealed class KitPreset
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = "kit";
    public bool IsBuiltIn { get; set; }
    public bool ClearBeforeApply { get; set; }
    public List<KitSlotEntry> Entries { get; set; } = new();
}

public sealed class SaveFileInfo
{
    public string FileName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public SaveSourcePlatform Platform { get; set; }
    public long SizeBytes { get; set; }
    public DateTimeOffset LastModifiedUtc { get; set; }
    public bool IsEditableDirectly { get; set; } = true;
    public string? Note { get; set; }
}

public sealed class SaveBackupInfo
{
    public string BackupFileName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string OriginalSaveName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public long SizeBytes { get; set; }
    public string? OriginalSha256 { get; set; }
    public string? Summary { get; set; }
}
