namespace AstroInventory.Core.Models;

public sealed class AssemblyNode
{
    public string ItemId { get; set; } = string.Empty;
    public int? SlotIndex { get; set; }
    public string? SlotName { get; set; }
    public string? FillAllSubslotsWithItemId { get; set; }
    public List<AssemblyNode> Children { get; set; } = new();
}

public sealed class AssemblyBlueprint
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = "platform";
    public bool IsBuiltIn { get; set; }
    public AssemblyNode Root { get; set; } = new();
}
