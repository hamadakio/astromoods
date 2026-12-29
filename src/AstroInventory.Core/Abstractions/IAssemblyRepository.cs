using AstroInventory.Core.Models;

namespace AstroInventory.Core.Abstractions;

public interface IAssemblyRepository
{
    Task<IReadOnlyList<AssemblyBlueprint>> GetAllAsync(CancellationToken ct = default);
    Task<AssemblyBlueprint?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<AssemblyBlueprint> SaveAsync(AssemblyBlueprint blueprint, CancellationToken ct = default);
    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
}
