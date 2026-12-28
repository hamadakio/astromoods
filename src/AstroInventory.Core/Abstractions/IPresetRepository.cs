using AstroInventory.Core.Models;

namespace AstroInventory.Core.Abstractions;

public interface IPresetRepository
{
    Task<IReadOnlyList<KitPreset>> GetAllAsync(CancellationToken ct = default);
    Task<KitPreset?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<KitPreset> SaveAsync(KitPreset preset, CancellationToken ct = default);
    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
}
