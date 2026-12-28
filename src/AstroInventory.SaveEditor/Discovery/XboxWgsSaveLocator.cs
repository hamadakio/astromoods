using AstroInventory.Core.Models;

namespace AstroInventory.SaveEditor.Discovery;

public static class XboxWgsSaveLocator
{
    public static IReadOnlyList<SaveFileInfo> Discover(string? packagesRootOverride = null)
    {
        var packagesRoot = packagesRootOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages");

        if (!Directory.Exists(packagesRoot))
        {
            return Array.Empty<SaveFileInfo>();
        }

        var results = new List<SaveFileInfo>();
        foreach (var pkgDir in Directory.EnumerateDirectories(packagesRoot, "SystemEraSoftworks*"))
        {
            var wgsDir = Path.Combine(pkgDir, "SystemAppData", "wgs");
            if (!Directory.Exists(wgsDir)) continue;

            foreach (var userDir in Directory.EnumerateDirectories(wgsDir))
            {
                var userDirName = Path.GetFileName(userDir);
                if (string.Equals(userDirName, "t", StringComparison.OrdinalIgnoreCase)) continue;

                foreach (var containerDir in Directory.EnumerateDirectories(userDir))
                {
                    var indexFile = Directory.EnumerateFiles(containerDir, "container.*").FirstOrDefault();
                    if (indexFile is null) continue;

                    try
                    {
                        var info = new FileInfo(containerDir);
                        var totalSize = Directory.EnumerateFiles(containerDir).Sum(f => new FileInfo(f).Length);
                        results.Add(new SaveFileInfo
                        {
                            FileName = $"WGS_{Path.GetFileName(containerDir)[..Math.Min(8, Path.GetFileName(containerDir).Length)]}",
                            FullPath = containerDir,
                            Platform = SaveSourcePlatform.XboxWgs,
                            SizeBytes = totalSize,
                            LastModifiedUtc = info.LastWriteTimeUtc,
                            IsEditableDirectly = false,
                            Note = "Contêiner Xbox/MS Store (wgs). Por segurança contra conflito de Cloud Sync, exporte para .savegame antes de editar."
                        });
                    }
                    catch
                    {
                        // Skip inaccessible container
                    }
                }
            }
        }

        return results;
    }
}
