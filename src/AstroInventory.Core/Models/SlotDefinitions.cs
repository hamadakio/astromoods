namespace AstroInventory.Core.Models;

public sealed record SlotDefinition(string SlotId, SlotGroup Group, int Index, string Label);

public static class SlotDefinitions
{
    public static IReadOnlyList<SlotDefinition> All { get; } = new[]
    {
        new SlotDefinition("main_0", SlotGroup.Main, 0, "Slot 1"),
        new SlotDefinition("main_1", SlotGroup.Main, 1, "Slot 2"),
        new SlotDefinition("main_2", SlotGroup.Main, 2, "Slot 3"),
        new SlotDefinition("main_3", SlotGroup.Main, 3, "Slot 4"),
        new SlotDefinition("main_4", SlotGroup.Main, 4, "Slot 5"),
        new SlotDefinition("main_5", SlotGroup.Main, 5, "Slot 6"),
        new SlotDefinition("main_6", SlotGroup.Main, 6, "Slot 7"),
        new SlotDefinition("main_7", SlotGroup.Main, 7, "Slot 8"),
        new SlotDefinition("aux_left", SlotGroup.Aux, 0, "Ombro Esq."),
        new SlotDefinition("aux_right", SlotGroup.Aux, 1, "Ombro Dir."),
        new SlotDefinition("tool_0", SlotGroup.TerrainTool, 0, "Tool 1"),
        new SlotDefinition("tool_1", SlotGroup.TerrainTool, 1, "Tool 2"),
        new SlotDefinition("tool_2", SlotGroup.TerrainTool, 2, "Tool 3")
    };

    private static readonly Dictionary<string, SlotDefinition> ById =
        All.ToDictionary(s => s.SlotId, StringComparer.OrdinalIgnoreCase);

    public static SlotDefinition? Find(string? slotId) =>
        string.IsNullOrWhiteSpace(slotId) ? null : ById.GetValueOrDefault(slotId);

    public static List<SlotState> CreateEmptySlots() =>
        All.Select(d => new SlotState
        {
            SlotId = d.SlotId,
            Group = d.Group,
            Index = d.Index,
            Occupied = false,
            Amount = 0,
            MaxAmount = 1
        }).ToList();
}
