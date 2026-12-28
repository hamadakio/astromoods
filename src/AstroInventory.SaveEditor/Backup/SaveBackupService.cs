using System.Security.Cryptography;
using System.Text.Json;
using AstroInventory.Core.Models;

namespace AstroInventory.SaveEditor.Backup;

public sealed class SaveBackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private sealed class BackupMetadata
    {
        public string OriginalSaveName { get; set; } = string.Empty;
        public DateTimeOffset CreatedAtUtc { get; set; }
        public string? OriginalSha256 { get; set; }
        public string? Summary { get; set; }
    }

    private readonly string? _backupDirOverride;

    public SaveBackupService(string? backupDirOverride = null)
    {
        _backupDirOverride = backupDirOverride;
    }

    public string GetBackupDirectoryFor(string savePath)
    {
        if (!string.IsNullOrWhiteSpace(_backupDirOverride))
        {
            return _backupDirOverride;
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(savePath))
            ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(dir, "AstroInventoryBackups");
    }

    public async Task<SaveBackupInfo> CreateBackupAsync(string savePath, string? summary = null, CancellationToken ct = default)
    {
        var fullSavePath = Path.GetFullPath(savePath);
        if (!File.Exists(fullSavePath))
        {
            throw new FileNotFoundException($"Save não encontrado para backup: {fullSavePath}", fullSavePath);
        }

        var backupDir = GetBackupDirectoryFor(fullSavePath);
        Directory.CreateDirectory(backupDir);

        var baseName = Path.GetFileNameWithoutExtension(fullSavePath);
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var backupFileName = $"{baseName}_{timestamp}.bak";
        var backupFullPath = Path.Combine(backupDir, backupFileName);

        // Avoid collision if two backups happen within the same second
        var suffix = 1;
        while (File.Exists(backupFullPath))
        {
            backupFileName = $"{baseName}_{timestamp}_{suffix}.bak";
            backupFullPath = Path.Combine(backupDir, backupFileName);
            suffix++;
        }

        var originalBytes = await File.ReadAllBytesAsync(fullSavePath, ct);
        var sha256 = Convert.ToHexString(SHA256.HashData(originalBytes));

        await File.WriteAllBytesAsync(backupFullPath, originalBytes, ct);

        // Verify written backup matches original byte count and hash
        var verifyBytes = await File.ReadAllBytesAsync(backupFullPath, ct);
        var verifyHash = Convert.ToHexString(SHA256.HashData(verifyBytes));
        if (!string.Equals(sha256, verifyHash, StringComparison.Ordinal))
        {
            throw new IOException($"Falha na verificação de integridade do backup: {backupFullPath}");
        }

        var createdUtc = DateTimeOffset.UtcNow;
        var meta = new BackupMetadata
        {
            OriginalSaveName = Path.GetFileName(fullSavePath),
            CreatedAtUtc = createdUtc,
            OriginalSha256 = sha256,
            Summary = summary ?? "Backup automático"
        };

        var metaPath = backupFullPath + ".meta.json";
        await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(meta, JsonOptions), ct);

        return new SaveBackupInfo
        {
            BackupFileName = backupFileName,
            FullPath = backupFullPath,
            OriginalSaveName = meta.OriginalSaveName,
            CreatedAtUtc = createdUtc,
            SizeBytes = originalBytes.LongLength,
            OriginalSha256 = sha256,
            Summary = meta.Summary
        };
    }

    public async Task<IReadOnlyList<SaveBackupInfo>> ListBackupsAsync(string savePath, CancellationToken ct = default)
    {
        var fullSavePath = Path.GetFullPath(savePath);
        var backupDir = GetBackupDirectoryFor(fullSavePath);
        if (!Directory.Exists(backupDir))
        {
            return Array.Empty<SaveBackupInfo>();
        }

        var baseName = Path.GetFileNameWithoutExtension(fullSavePath);
        var prefix = baseName + "_";
        var results = new List<SaveBackupInfo>();

        foreach (var bakPath in Directory.EnumerateFiles(backupDir, "*.bak", SearchOption.TopDirectoryOnly))
        {
            var fileName = Path.GetFileName(bakPath);
            if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var info = new FileInfo(bakPath);
            BackupMetadata? meta = null;
            var metaPath = bakPath + ".meta.json";
            if (File.Exists(metaPath))
            {
                try
                {
                    var metaJson = await File.ReadAllTextAsync(metaPath, ct);
                    meta = JsonSerializer.Deserialize<BackupMetadata>(metaJson, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                }
                catch
                {
                    // Ignore corrupt metadata sidecar
                }
            }

            results.Add(new SaveBackupInfo
            {
                BackupFileName = fileName,
                FullPath = info.FullName,
                OriginalSaveName = meta?.OriginalSaveName ?? Path.GetFileName(fullSavePath),
                CreatedAtUtc = meta?.CreatedAtUtc ?? info.LastWriteTimeUtc,
                SizeBytes = info.Length,
                OriginalSha256 = meta?.OriginalSha256,
                Summary = meta?.Summary ?? "Backup"
            });
        }

        return results.OrderByDescending(b => b.CreatedAtUtc).ThenByDescending(b => b.BackupFileName).ToList();
    }

    public async Task<SaveBackupInfo> RestoreBackupAsync(string savePath, string backupPath, CancellationToken ct = default)
    {
        var fullSavePath = Path.GetFullPath(savePath);
        var fullBackupPath = Path.GetFullPath(backupPath);

        if (!File.Exists(fullBackupPath))
        {
            throw new FileNotFoundException($"Arquivo de backup não encontrado: {fullBackupPath}", fullBackupPath);
        }

        // Safety backup of current file before overwriting with restore
        var safetyBackup = await CreateBackupAsync(fullSavePath, "Backup pré-restauração", ct);

        var restoreBytes = await File.ReadAllBytesAsync(fullBackupPath, ct);
        var tmpPath = $"{fullSavePath}.{Guid.NewGuid():N}.restore.tmp";
        await File.WriteAllBytesAsync(tmpPath, restoreBytes, ct);
        File.Move(tmpPath, fullSavePath, overwrite: true);

        return safetyBackup;
    }
}
