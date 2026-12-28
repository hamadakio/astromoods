using System.Text.Json;
using System.Text.Json.Serialization;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;

namespace AstroInventory.Core.Services;

public sealed class ItemCatalogService : IItemCatalogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly List<CatalogItem> _items;
    private readonly Dictionary<string, CatalogItem> _byId;
    private readonly Dictionary<string, CatalogItem> _byPath;

    public string GameVersion { get; }

    public ItemCatalogService(string? catalogPath = null)
    {
        var resolvedPath = catalogPath ?? Path.Combine(AppContext.BaseDirectory, "Data", "items-catalog.json");
        if (!File.Exists(resolvedPath))
        {
            throw new FileNotFoundException($"Items catalog file not found: {resolvedPath}", resolvedPath);
        }

        var json = File.ReadAllText(resolvedPath);
        var doc = JsonSerializer.Deserialize<ItemsCatalogDocument>(json, JsonOptions)
            ?? throw new InvalidDataException($"Unable to deserialize items catalog: {resolvedPath}");

        GameVersion = doc.GameVersion;
        _items = doc.Items;
        _byId = _items.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);

        _byPath = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _items)
        {
            RegisterPath(item.BlueprintPath, item);
            RegisterPath(item.ItemTypePath, item);
            RegisterPath(item.SaveClassName, item);
        }
    }

    private void RegisterPath(string? path, CatalogItem item)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            _byPath.TryAdd(path.Trim(), item);
        }
    }

    public IReadOnlyList<CatalogItem> GetAll() => _items;

    public IReadOnlyList<CatalogItem> Search(string? query, ItemCategory? category = null)
    {
        IEnumerable<CatalogItem> result = _items;

        if (category.HasValue)
        {
            result = result.Where(i => i.Category == category.Value);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            result = result.Where(i =>
                i.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                i.NamePt.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                i.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                i.Tags.Any(t => t.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        return result.ToList();
    }

    public CatalogItem? GetById(string id) =>
        string.IsNullOrWhiteSpace(id) ? null : _byId.GetValueOrDefault(id.Trim());

    public CatalogItem? FindByAssetPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var trimmed = path.Trim();
        if (_byPath.TryGetValue(trimmed, out var exact))
        {
            return exact;
        }

        // Fallback matching on short class name
        var dotIndex = trimmed.LastIndexOf('.');
        var shortName = dotIndex >= 0 && dotIndex < trimmed.Length - 1
            ? trimmed[(dotIndex + 1)..]
            : trimmed;

        return _items.FirstOrDefault(i =>
            i.BlueprintPath.EndsWith("." + shortName, StringComparison.OrdinalIgnoreCase) ||
            i.ItemTypePath.EndsWith("." + shortName, StringComparison.OrdinalIgnoreCase) ||
            i.SaveClassName.EndsWith("." + shortName, StringComparison.OrdinalIgnoreCase));
    }
}
