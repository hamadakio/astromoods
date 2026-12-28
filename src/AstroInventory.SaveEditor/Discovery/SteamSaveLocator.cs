using AstroInventory.Core.Models;

namespace AstroInventory.SaveEditor.Discovery;

public static class SteamSaveLocator
{
    public static string GetDefaultDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Astro",
            "Saved",
            "SaveGames");

    public static IReadOnlyList<SaveFileInfo> Discover(string? directoryOverride = null)
    {
        var dir = directoryOverride ?? GetDefaultDirectory();
        if (!Directory.Exists(dir))
        {
            return Array.Empty<SaveFileInfo>();
        }

        var results = new List<SaveFileInfo>();
        foreach (var path in Directory.EnumerateFiles(dir, "*.savegame", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var info = new FileInfo(path);
                results.Add(new SaveFileInfo
                {
                    FileName = info.Name,
                    FullPath = info.FullName,
                    Platform = SaveSourcePlatform.Steam,
                    SizeBytes = info.Length,
                    LastModifiedUtc = info.LastWriteTimeUtc,
                    IsEditableDirectly = true,
                    Note = "Save Steam (.savegame direto)"
                });
            }
            catch
            {
                // Skip unreadable files
            }
        }

        return results;
    }
}
