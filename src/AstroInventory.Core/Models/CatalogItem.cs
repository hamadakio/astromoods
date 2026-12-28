namespace AstroInventory.Core.Models;

public sealed class CatalogItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string NamePt { get; set; } = string.Empty;
    public ItemCategory Category { get; set; }
    public int Tier { get; set; } = 1;
    public List<SlotGroup> AllowedSlotGroups { get; set; } = new() { SlotGroup.Main, SlotGroup.Aux };
    public bool IsStackable { get; set; }
    public int DefaultAmount { get; set; } = 1;
    public int MaxAmount { get; set; } = 1;
    public string BlueprintPath { get; set; } = string.Empty;
    public string ItemTypePath { get; set; } = string.Empty;
    public string SaveClassName { get; set; } = string.Empty;
    public string Icon { get; set; } = "default";
    public string AccentColor { get; set; } = "#00D4FF";
    public List<string> Tags { get; set; } = new();
}

public sealed class ItemsCatalogDocument
{
    public int SchemaVersion { get; set; } = 1;
    public string GameVersion { get; set; } = "1.32+";
    public List<CatalogItem> Items { get; set; } = new();
}
