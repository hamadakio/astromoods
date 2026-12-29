using System.Text.Json;
using System.Text.Json.Serialization;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;

namespace AstroInventory.Core.Services;

public sealed class JsonAssemblyRepository : IAssemblyRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _builtInPath;
    private readonly string _userPath;
    private List<AssemblyBlueprint>? _builtIn;
    private List<AssemblyBlueprint>? _userAssemblies;

    public JsonAssemblyRepository(string? builtInPath = null, string? userPath = null)
    {
        _builtInPath = builtInPath ?? Path.Combine(AppContext.BaseDirectory, "Data", "default-assemblies.json");
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _userPath = userPath ?? Path.Combine(localAppData, "AstroInventory", "assemblies.json");
    }

    public async Task<IReadOnlyList<AssemblyBlueprint>> GetAllAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);
            return _builtIn!.Concat(_userAssemblies!).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AssemblyBlueprint?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        var all = await GetAllAsync(ct);
        return all.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<AssemblyBlueprint> SaveAsync(AssemblyBlueprint blueprint, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(blueprint.Name))
        {
            throw new ArgumentException("Assembly name is required.", nameof(blueprint));
        }

        if (blueprint.Root is null || string.IsNullOrWhiteSpace(blueprint.Root.ItemId))
        {
            throw new ArgumentException("Assembly root itemId is required.", nameof(blueprint));
        }

        await _gate.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);

            var cleanId = string.IsNullOrWhiteSpace(blueprint.Id)
                ? $"asm-{Guid.NewGuid():N}"[..16]
                : blueprint.Id.Trim();

            if (_builtIn!.Any(b => string.Equals(b.Id, cleanId, StringComparison.OrdinalIgnoreCase)))
            {
                cleanId = $"asm-{Guid.NewGuid():N}"[..16];
            }

            var saved = new AssemblyBlueprint
            {
                Id = cleanId,
                Name = blueprint.Name.Trim(),
                Description = blueprint.Description?.Trim() ?? string.Empty,
                Icon = string.IsNullOrWhiteSpace(blueprint.Icon) ? "platform" : blueprint.Icon.Trim(),
                IsBuiltIn = false,
                Root = CloneNode(blueprint.Root)
            };

            var existingIndex = _userAssemblies!.FindIndex(a => string.Equals(a.Id, cleanId, StringComparison.OrdinalIgnoreCase));
            if (existingIndex >= 0)
            {
                _userAssemblies[existingIndex] = saved;
            }
            else
            {
                _userAssemblies.Add(saved);
            }

            await PersistAsync(ct);
            return saved;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);

            if (_builtIn!.Any(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            var removed = _userAssemblies!.RemoveAll(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
            {
                await PersistAsync(ct);
            }

            return removed;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static AssemblyNode CloneNode(AssemblyNode node) => new()
    {
        ItemId = node.ItemId,
        SlotIndex = node.SlotIndex,
        SlotName = node.SlotName,
        FillAllSubslotsWithItemId = node.FillAllSubslotsWithItemId,
        Children = (node.Children ?? new()).Select(CloneNode).ToList()
    };

    private async Task EnsureLoadedAsync(CancellationToken ct)
    {
        if (_builtIn is null)
        {
            if (File.Exists(_builtInPath))
            {
                await using var stream = File.OpenRead(_builtInPath);
                _builtIn = await JsonSerializer.DeserializeAsync<List<AssemblyBlueprint>>(stream, JsonOptions, ct) ?? new();
                foreach (var a in _builtIn)
                {
                    a.IsBuiltIn = true;
                }
            }
            else
            {
                _builtIn = new();
            }
        }

        if (_userAssemblies is null)
        {
            if (File.Exists(_userPath))
            {
                try
                {
                    await using var stream = File.OpenRead(_userPath);
                    _userAssemblies = await JsonSerializer.DeserializeAsync<List<AssemblyBlueprint>>(stream, JsonOptions, ct) ?? new();
                    foreach (var a in _userAssemblies)
                    {
                        a.IsBuiltIn = false;
                    }
                }
                catch
                {
                    _userAssemblies = new();
                }
            }
            else
            {
                _userAssemblies = new();
            }
        }
    }

    private async Task PersistAsync(CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_userPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = $"{_userPath}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(_userAssemblies, JsonOptions);
        await File.WriteAllTextAsync(tmpPath, json, ct);
        File.Move(tmpPath, _userPath, overwrite: true);
    }
}
