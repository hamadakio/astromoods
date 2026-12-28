using AstroInventory.Core.Models;

namespace AstroInventory.Core.Abstractions;

public interface IInventoryProvider
{
    OperationMode Mode { get; }
    event EventHandler<BackpackState>? StateChanged;

    Task<BackpackState> GetStateAsync(CancellationToken ct = default);
    Task<CommandResult> SpawnItemAsync(SpawnItemRequest request, CancellationToken ct = default);
    Task<CommandResult> RemoveSlotItemAsync(string slotId, CancellationToken ct = default);
    Task<CommandResult> ClearBackpackAsync(ClearBackpackRequest request, CancellationToken ct = default);
    Task<CommandResult> SetItemAmountAsync(SetAmountRequest request, CancellationToken ct = default);
    Task<CommandResult> ApplyKitAsync(KitPreset preset, CancellationToken ct = default);
    Task<CommandResult> ExecuteUtilityAsync(UtilityActionRequest request, CancellationToken ct = default);
}
