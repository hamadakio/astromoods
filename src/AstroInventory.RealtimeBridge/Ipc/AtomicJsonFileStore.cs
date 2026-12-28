using System.Text.Json;
using System.Text.Json.Serialization;

namespace AstroInventory.RealtimeBridge.Ipc;

public static class AtomicJsonFileStore
{
    public static readonly JsonSerializerOptions DefaultJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task WriteAtomicAsync<T>(
        string filePath,
        T value,
        CancellationToken ct = default,
        int maxRetries = 5)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(value, DefaultJsonOptions);
        var tmpPath = $"{filePath}.{Guid.NewGuid():N}.tmp";

        try
        {
            await using (var fs = new FileStream(
                tmpPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                useAsync: true))
            await using (var writer = new StreamWriter(fs))
            {
                await writer.WriteAsync(json.AsMemory(), ct);
                await writer.FlushAsync(ct);
                await fs.FlushAsync(ct);
            }

            Exception? lastError = null;
            for (var attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    File.Move(tmpPath, filePath, overwrite: true);
                    return;
                }
                catch (IOException ex) when (attempt < maxRetries)
                {
                    lastError = ex;
                    await Task.Delay(25 * attempt, ct);
                }
                catch (UnauthorizedAccessException ex) when (attempt < maxRetries)
                {
                    lastError = ex;
                    await Task.Delay(25 * attempt, ct);
                }
            }

            throw new IOException($"Failed to atomically move '{tmpPath}' to '{filePath}'.", lastError);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); } catch { /* best-effort cleanup */ }
            }
        }
    }

    public static async Task<T?> ReadWithRetryAsync<T>(
        string filePath,
        CancellationToken ct = default,
        int maxRetries = 5)
    {
        if (!File.Exists(filePath))
        {
            return default;
        }

        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                await using var fs = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete,
                    bufferSize: 4096,
                    useAsync: true);

                if (fs.Length == 0)
                {
                    if (attempt < maxRetries)
                    {
                        await Task.Delay(20 * attempt, ct);
                        continue;
                    }
                    return default;
                }

                return await JsonSerializer.DeserializeAsync<T>(fs, DefaultJsonOptions, ct);
            }
            catch (FileNotFoundException)
            {
                return default;
            }
            catch (IOException) when (attempt < maxRetries)
            {
                await Task.Delay(20 * attempt, ct);
            }
            catch (JsonException) when (attempt < maxRetries)
            {
                await Task.Delay(20 * attempt, ct);
            }
        }

        return default;
    }
}
