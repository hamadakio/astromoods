using AstroInventory.Core.Models;

namespace AstroInventory.SaveEditor.Discovery;

public sealed class SaveDiscoveryService
{
    public IReadOnlyList<SaveFileInfo> DiscoverAll(string? steamDirOverride = null, string? xboxPackagesOverride = null)
    {
        var all = new List<SaveFileInfo>();
        all.AddRange(SteamSaveLocator.Discover(steamDirOverride));
        all.AddRange(XboxWgsSaveLocator.Discover(xboxPackagesOverride));

        return all
            .OrderByDescending(s => s.LastModifiedUtc)
            .ToList();
    }

    public static SaveFileInfo FromManualPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException($"Arquivo .savegame não encontrado: {path}", path);
        }

        var info = new FileInfo(path);
        return new SaveFileInfo
        {
            FileName = info.Name,
            FullPath = info.FullName,
            Platform = SaveSourcePlatform.Manual,
            SizeBytes = info.Length,
            LastModifiedUtc = info.LastWriteTimeUtc,
            IsEditableDirectly = info.Extension.Equals(".savegame", StringComparison.OrdinalIgnoreCase),
            Note = "Arquivo selecionado manualmente"
        };
    }
}
