using System.Text.Json;
using System.Text.Json.Serialization;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;

namespace AstroInventory.Core.Services;

public sealed class JsonPresetRepository : IPresetRepository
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
    private List<KitPreset>? _builtIn;
    private List<KitPreset>? _userPresets;

    public JsonPresetRepository(string? builtInPath = null, string? userPath = null)
    {
        _builtInPath = builtInPath ?? Path.Combine(AppContext.BaseDirectory, "Data", "default-presets.json");
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _userPath = userPath ?? Path.Combine(localAppData, "AstroInventory", "presets.json");
    }

    public async Task<IReadOnlyList<KitPreset>> GetAllAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);
            return _builtIn!.Concat(_userPresets!).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<KitPreset?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        var all = await GetAllAsync(ct);
        return all.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<KitPreset> SaveAsync(KitPreset preset, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(preset.Name))
        {
            throw new ArgumentException("Preset name is required.", nameof(preset));
        }

        await _gate.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);

            var cleanId = string.IsNullOrWhiteSpace(preset.Id)
                ? $"custom-{Guid.NewGuid():N}"[..16]
                : preset.Id.Trim();

            if (_builtIn!.Any(b => string.Equals(b.Id, cleanId, StringComparison.OrdinalIgnoreCase)))
            {
                cleanId = $"custom-{Guid.NewGuid():N}"[..16];
            }

            var saved = new KitPreset
            {
                Id = cleanId,
                Name = preset.Name.Trim(),
                Description = preset.Description?.Trim() ?? string.Empty,
                Icon = string.IsNullOrWhiteSpace(preset.Icon) ? "kit" : preset.Icon.Trim(),
                IsBuiltIn = false,
                ClearBeforeApply = preset.ClearBeforeApply,
                Entries = preset.Entries.Select(e => new KitSlotEntry
                {
                    SlotId = e.SlotId,
                    ItemId = e.ItemId,
                    Amount = e.Amount
                }).ToList()
            };

            var existingIndex = _userPresets!.FindIndex(p => string.Equals(p.Id, cleanId, StringComparison.OrdinalIgnoreCase));
            if (existingIndex >= 0)
            {
                _userPresets[existingIndex] = saved;
            }
            else
            {
                _userPresets.Add(saved);
            }

            await PersistUserPresetsAsync(ct);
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

            var removed = _userPresets!.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
            {
                await PersistUserPresetsAsync(ct);
            }

            return removed;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnsureLoadedAsync(CancellationToken ct)
    {
        if (_builtIn is null)
        {
            if (File.Exists(_builtInPath))
            {
                await using var stream = File.OpenRead(_builtInPath);
                _builtIn = await JsonSerializer.DeserializeAsync<List<KitPreset>>(stream, JsonOptions, ct) ?? new();
                foreach (var p in _builtIn)
                {
                    p.IsBuiltIn = true;
                }
            }
            else
            {
                _builtIn = new();
            }
        }

        if (_userPresets is null)
        {
            if (File.Exists(_userPath))
            {
                try
                {
                    await using var stream = File.OpenRead(_userPath);
                    _userPresets = await JsonSerializer.DeserializeAsync<List<KitPreset>>(stream, JsonOptions, ct) ?? new();
                    foreach (var p in _userPresets)
                    {
                        p.IsBuiltIn = false;
                    }
                }
                catch
                {
                    _userPresets = new();
                }
            }
            else
            {
                _userPresets = new();
            }
        }
    }

    private async Task PersistUserPresetsAsync(CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_userPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = $"{_userPath}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(_userPresets, JsonOptions);
        await File.WriteAllTextAsync(tmpPath, json, ct);
        File.Move(tmpPath, _userPath, overwrite: true);
    }
}
