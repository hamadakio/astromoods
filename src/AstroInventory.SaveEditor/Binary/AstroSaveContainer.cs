using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;

namespace AstroInventory.SaveEditor.Binary;

public sealed class AstroSaveContainerData
{
    public required byte[] HeaderPrefix12 { get; init; }
    public required uint UncompressedSize { get; init; }
    public required byte[] DecompressedPayload { get; init; }
    public required string OriginalFileSha256 { get; init; }
    public required string DecompressedSha256 { get; init; }
}

public static class AstroSaveContainer
{
    public const int HeaderSize = 16;

    /// <summary>
    /// Fixed 12-byte magic prefix used by Astroneer `.savegame` container files.
    /// Followed by uint32 little-endian uncompressed size and zlib stream.
    /// </summary>
    public static ReadOnlySpan<byte> DefaultHeaderMagic =>
    [
        0xBE, 0x40, 0x37, 0x4A,
        0xEE, 0x0B, 0x74, 0xA3,
        0x01, 0x00, 0x00, 0x00
    ];

    public static AstroSaveContainerData ReadFromFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return Read(bytes);
    }

    public static AstroSaveContainerData Read(ReadOnlySpan<byte> rawFileBytes)
    {
        if (rawFileBytes.Length < HeaderSize + 2)
        {
            throw new InvalidDataException($"Arquivo .savegame muito pequeno ({rawFileBytes.Length} bytes).");
        }

        var headerPrefix = rawFileBytes[..12].ToArray();
        var uncompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(rawFileBytes.Slice(12, 4));
        var compressedSlice = rawFileBytes[HeaderSize..].ToArray();

        using var input = new MemoryStream(compressedSlice, writable: false);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        var decompressed = output.ToArray();

        if (decompressed.LongLength != uncompressedSize)
        {
            throw new InvalidDataException(
                $"Tamanho descompactado divergente: cabeçalho indica {uncompressedSize} bytes, mas zlib retornou {decompressed.LongLength} bytes.");
        }

        return new AstroSaveContainerData
        {
            HeaderPrefix12 = headerPrefix,
            UncompressedSize = uncompressedSize,
            DecompressedPayload = decompressed,
            OriginalFileSha256 = Convert.ToHexString(SHA256.HashData(rawFileBytes)),
            DecompressedSha256 = Convert.ToHexString(SHA256.HashData(decompressed))
        };
    }

    public static byte[] WriteBytes(ReadOnlySpan<byte> decompressedPayload, ReadOnlySpan<byte> headerPrefix12)
    {
        if (headerPrefix12.Length != 12)
        {
            throw new ArgumentException("HeaderPrefix12 must be exactly 12 bytes.", nameof(headerPrefix12));
        }

        using var output = new MemoryStream();
        output.Write(headerPrefix12);

        Span<byte> sizeBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(sizeBytes, (uint)decompressedPayload.Length);
        output.Write(sizeBytes);

        // Leave output open and dispose ZLibStream before reading output.ToArray() so Adler-32 trailer is flushed!
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(decompressedPayload);
        }

        return output.ToArray();
    }

    public static void WriteAtomicValidated(string targetPath, ReadOnlySpan<byte> decompressedPayload, ReadOnlySpan<byte> headerPrefix12)
    {
        var fullPath = Path.GetFullPath(targetPath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var encoded = WriteBytes(decompressedPayload, headerPrefix12);

        // Round-trip integrity verification BEFORE touching original file
        var check = Read(encoded);
        if (!check.DecompressedPayload.AsSpan().SequenceEqual(decompressedPayload))
        {
            throw new InvalidDataException("Falha na validação pós-gravação: payload recompactado não corresponde aos dados em memória.");
        }

        var tmpPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(tmpPath, encoded);
            File.Move(tmpPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); } catch { /* ignore */ }
            }
        }
    }
}
