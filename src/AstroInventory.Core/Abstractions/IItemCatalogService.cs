using AstroInventory.Core.Models;

namespace AstroInventory.Core.Abstractions;

public interface IItemCatalogService
{
    string GameVersion { get; }
    IReadOnlyList<CatalogItem> GetAll();
    IReadOnlyList<CatalogItem> Search(string? query, ItemCategory? category = null);
    CatalogItem? GetById(string id);
    CatalogItem? FindByAssetPath(string? path);
}
