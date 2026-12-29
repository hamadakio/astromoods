using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using Org.BouncyCastle.Utilities.Zlib;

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
    /// Astroneer/UE4 strictly requires zlib with a 4 KiB sliding window (windowBits = 12).
    /// This yields CMF = 0x48 (CINFO=4, CM=8) and FLG = 0x89 at default compression level.
    /// Standard .NET ZLibStream uses windowBits = 15 (0x78 0x9C), which Astroneer rejects.
    /// </summary>
    public const int AstroneerZlibWindowBits = 12;
    public const byte AstroneerZlibCmf = 0x48;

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

        var compressed = CompressZlibWindow12(decompressedPayload);

        var output = new byte[HeaderSize + compressed.Length];
        headerPrefix12.CopyTo(output.AsSpan(0, 12));
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(12, 4), (uint)decompressedPayload.Length);
        compressed.CopyTo(output.AsSpan(HeaderSize));
        return output;
    }

    private static byte[] CompressZlibWindow12(ReadOnlySpan<byte> input)
    {
        var inputBytes = input.ToArray();
        var z = new ZStream();
        try
        {
            var initErr = z.deflateInit(JZlib.Z_DEFAULT_COMPRESSION, AstroneerZlibWindowBits);
            if (initErr != JZlib.Z_OK)
            {
                throw new InvalidDataException($"Falha ao inicializar compressor zlib windowBits={AstroneerZlibWindowBits}: código {initErr} ({z.msg}).");
            }

            z.next_in = inputBytes;
            z.next_in_index = 0;
            z.avail_in = inputBytes.Length;

            using var output = new MemoryStream(Math.Max(64, inputBytes.Length / 2));
            var outBuf = new byte[65536];

            while (z.avail_in > 0)
            {
                z.next_out = outBuf;
                z.next_out_index = 0;
                z.avail_out = outBuf.Length;

                var err = z.deflate(JZlib.Z_NO_FLUSH);
                if (err != JZlib.Z_OK)
                {
                    throw new InvalidDataException($"Erro durante compressão zlib windowBits={AstroneerZlibWindowBits}: código {err} ({z.msg}).");
                }

                var produced = outBuf.Length - z.avail_out;
                if (produced > 0)
                {
                    output.Write(outBuf, 0, produced);
                }
            }

            while (true)
            {
                z.next_out = outBuf;
                z.next_out_index = 0;
                z.avail_out = outBuf.Length;

                var err = z.deflate(JZlib.Z_FINISH);
                var produced = outBuf.Length - z.avail_out;
                if (produced > 0)
                {
                    output.Write(outBuf, 0, produced);
                }

                if (err == JZlib.Z_STREAM_END)
                {
                    break;
                }

                if (err != JZlib.Z_OK)
                {
                    throw new InvalidDataException($"Erro ao finalizar compressão zlib windowBits={AstroneerZlibWindowBits}: código {err} ({z.msg}).");
                }
            }

            var result = output.ToArray();
            if (result.Length < 2 || result[0] != AstroneerZlibCmf || ((result[0] << 8) + result[1]) % 31 != 0)
            {
                throw new InvalidDataException(
                    $"Cabeçalho zlib inválido gerado para o Astroneer: {(result.Length >= 2 ? $"{result[0]:X2}-{result[1]:X2}" : "vazio")}. Esperado CMF=0x{AstroneerZlibCmf:X2}.");
            }

            return result;
        }
        finally
        {
            z.deflateEnd();
            z.free();
        }
    }

    public static byte[] DecompressStrictWindow12(ReadOnlySpan<byte> zlibPayload)
    {
        if (zlibPayload.Length < 6)
        {
            throw new InvalidDataException($"Fluxo zlib muito pequeno ({zlibPayload.Length} bytes).");
        }

        var cmf = zlibPayload[0];
        var flg = zlibPayload[1];
        if (cmf != AstroneerZlibCmf || ((cmf << 8) + flg) % 31 != 0)
        {
            throw new InvalidDataException(
                $"Cabeçalho zlib incompatível com o Astroneer (janela 4 KiB exigida): {cmf:X2}-{flg:X2}. Esperado CMF=0x{AstroneerZlibCmf:X2} (ex.: 48-89).");
        }

        var inputBytes = zlibPayload.ToArray();
        var z = new ZStream();
        try
        {
            var initErr = z.inflateInit(AstroneerZlibWindowBits);
            if (initErr != JZlib.Z_OK)
            {
                throw new InvalidDataException($"Falha ao inicializar descompressor zlib windowBits={AstroneerZlibWindowBits}: código {initErr} ({z.msg}).");
            }

            z.next_in = inputBytes;
            z.next_in_index = 0;
            z.avail_in = inputBytes.Length;

            using var output = new MemoryStream(Math.Max(64, inputBytes.Length * 2));
            var outBuf = new byte[65536];

            while (true)
            {
                z.next_out = outBuf;
                z.next_out_index = 0;
                z.avail_out = outBuf.Length;

                var err = z.inflate(JZlib.Z_NO_FLUSH);
                var produced = outBuf.Length - z.avail_out;
                if (produced > 0)
                {
                    output.Write(outBuf, 0, produced);
                }

                if (err == JZlib.Z_STREAM_END)
                {
                    break;
                }

                if (err != JZlib.Z_OK)
                {
                    throw new InvalidDataException($"Fluxo zlib rejeitado em modo estrito 4 KiB (windowBits={AstroneerZlibWindowBits}): código {err} ({z.msg}).");
                }

                if (produced == 0 && z.avail_in == 0)
                {
                    throw new InvalidDataException("Fluxo zlib truncado antes do marcador Z_STREAM_END.");
                }
            }

            return output.ToArray();
        }
        finally
        {
            z.inflateEnd();
            z.free();
        }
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

        // Strict Astroneer 4 KiB window validation + byte-exact round-trip BEFORE touching original file
        if (encoded.Length < HeaderSize + 6 || encoded[HeaderSize] != AstroneerZlibCmf)
        {
            throw new InvalidDataException("Falha na validação do cabeçalho zlib 4 KiB (0x48) antes de gravar o save.");
        }

        var headerUncompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(encoded.AsSpan(12, 4));
        if (headerUncompressedSize != (uint)decompressedPayload.Length)
        {
            throw new InvalidDataException("Falha na validação do tamanho descompactado no cabeçalho antes de gravar o save.");
        }

        var strictCheck = DecompressStrictWindow12(encoded.AsSpan(HeaderSize));
        if (!strictCheck.AsSpan().SequenceEqual(decompressedPayload))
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
