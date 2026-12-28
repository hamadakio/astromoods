using System.Buffers.Binary;
using System.Text;

namespace AstroInventory.SaveEditor.Binary;

public sealed record GvasCustomVersion(Guid Key, int Version);

public sealed class GvasHeader
{
    public string Magic { get; set; } = "GVAS";
    public int SaveGameVersion { get; set; } = 2;
    public int PackageVersion { get; set; } = 522;
    public ushort EngineMajor { get; set; } = 4;
    public ushort EngineMinor { get; set; } = 27;
    public ushort EnginePatch { get; set; } = 2;
    public uint EngineChangelist { get; set; }
    public string EngineBranch { get; set; } = "++UE4+Release-4.27";
    public int CustomVersionFormat { get; set; } = 3;
    public List<GvasCustomVersion> CustomVersions { get; set; } = new();
    public string SaveGameClassName { get; set; } = "/Script/Astro.AstroSave";
    public byte[] RawHeaderBytes { get; set; } = Array.Empty<byte>();
}

public sealed class GvasProperty
{
    public string Name { get; set; } = string.Empty;
    public string TypeName { get; set; } = string.Empty;
    public int ArrayIndex { get; set; }
    public bool HasGuid { get; set; }
    public Guid PropertyGuid { get; set; }
    public byte BoolValue { get; set; }
    public byte[] RawFullBytes { get; set; } = Array.Empty<byte>();
    public byte[] RawValueBytes { get; set; } = Array.Empty<byte>();
    public bool IsDirty { get; set; }

    public int ReadInt32() => RawValueBytes.Length >= 4
        ? BinaryPrimitives.ReadInt32LittleEndian(RawValueBytes)
        : 0;

    public float ReadFloat() => RawValueBytes.Length >= 4
        ? BinaryPrimitives.ReadSingleLittleEndian(RawValueBytes)
        : 0f;

    public string ReadFString()
    {
        if (RawValueBytes.Length < 4) return string.Empty;
        var offset = 0;
        return GvasBinaryIo.ReadFString(RawValueBytes, ref offset);
    }

    public void SetInt32(int value)
    {
        var buf = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buf, value);
        RawValueBytes = buf;
        IsDirty = true;
    }

    public void SetFloat(float value)
    {
        var buf = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(buf, value);
        RawValueBytes = buf;
        IsDirty = true;
    }

    public void SetFString(string value)
    {
        RawValueBytes = GvasBinaryIo.EncodeFString(value);
        IsDirty = true;
    }
}

public sealed class GvasDocument
{
    public bool IsGvas { get; set; }
    public GvasHeader? Header { get; set; }
    public List<GvasProperty> Properties { get; set; } = new();
    public byte[] RawNoneTerminatorAndTail { get; set; } = Array.Empty<byte>();
    public byte[] RawOriginalPayload { get; set; } = Array.Empty<byte>();
    public bool HasParseWarning { get; set; }
    public string? ParseWarning { get; set; }

    public GvasProperty? FindProperty(params string[] candidateNames) =>
        Properties.FirstOrDefault(p => candidateNames.Any(n => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)));

    public void SetOrAddIntProperty(string name, int value)
    {
        var prop = FindProperty(name);
        if (prop is not null && string.Equals(prop.TypeName, "IntProperty", StringComparison.OrdinalIgnoreCase))
        {
            prop.SetInt32(value);
            return;
        }

        var created = new GvasProperty
        {
            Name = name,
            TypeName = "IntProperty",
            ArrayIndex = 0,
            IsDirty = true
        };
        created.SetInt32(value);
        Properties.Add(created);
    }

    public void SetOrAddStrProperty(string name, string value)
    {
        var prop = FindProperty(name);
        if (prop is not null && string.Equals(prop.TypeName, "StrProperty", StringComparison.OrdinalIgnoreCase))
        {
            prop.SetFString(value);
            return;
        }

        var created = new GvasProperty
        {
            Name = name,
            TypeName = "StrProperty",
            ArrayIndex = 0,
            IsDirty = true
        };
        created.SetFString(value);
        Properties.Add(created);
    }

    public bool RemoveProperty(string name) =>
        Properties.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) > 0;
}

internal static class GvasBinaryIo
{
    public static int ReadInt32(ReadOnlySpan<byte> data, ref int offset)
    {
        var val = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));
        offset += 4;
        return val;
    }

    public static uint ReadUInt32(ReadOnlySpan<byte> data, ref int offset)
    {
        var val = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
        offset += 4;
        return val;
    }

    public static ushort ReadUInt16(ReadOnlySpan<byte> data, ref int offset)
    {
        var val = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2));
        offset += 2;
        return val;
    }

    public static long ReadInt64(ReadOnlySpan<byte> data, ref int offset)
    {
        var val = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(offset, 8));
        offset += 8;
        return val;
    }

    public static string ReadFString(ReadOnlySpan<byte> data, ref int offset)
    {
        var len = ReadInt32(data, ref offset);
        if (len == 0)
        {
            return string.Empty;
        }

        if (len > 0)
        {
            if (offset + len > data.Length)
            {
                throw new InvalidDataException($"FString length {len} exceeds buffer at offset {offset}.");
            }
            var str = Encoding.ASCII.GetString(data.Slice(offset, Math.Max(0, len - 1)));
            offset += len;
            return str;
        }

        // Negative length indicates UTF-16LE
        var charCount = -len;
        var byteCount = charCount * 2;
        if (offset + byteCount > data.Length)
        {
            throw new InvalidDataException($"UTF-16 FString length {byteCount} exceeds buffer at offset {offset}.");
        }
        var utf16 = Encoding.Unicode.GetString(data.Slice(offset, Math.Max(0, byteCount - 2)));
        offset += byteCount;
        return utf16;
    }

    public static void WriteFString(Stream stream, string value)
    {
        var bytes = EncodeFString(value);
        stream.Write(bytes);
    }

    public static byte[] EncodeFString(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return new byte[4]; // length 0
        }

        var isAscii = value.All(c => c <= 127);
        if (isAscii)
        {
            var payloadLen = value.Length + 1;
            var result = new byte[4 + payloadLen];
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(0, 4), payloadLen);
            Encoding.ASCII.GetBytes(value, result.AsSpan(4, value.Length));
            result[^1] = 0;
            return result;
        }

        var utf16Bytes = Encoding.Unicode.GetBytes(value);
        var charCount = (utf16Bytes.Length / 2) + 1;
        var outBuf = new byte[4 + utf16Bytes.Length + 2];
        BinaryPrimitives.WriteInt32LittleEndian(outBuf.AsSpan(0, 4), -charCount);
        Buffer.BlockCopy(utf16Bytes, 0, outBuf, 4, utf16Bytes.Length);
        return outBuf;
    }

    public static void WriteInt32(Stream stream, int value)
    {
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buf, value);
        stream.Write(buf);
    }

    public static void WriteInt64(Stream stream, long value)
    {
        Span<byte> buf = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buf, value);
        stream.Write(buf);
    }
}

public static class GvasReader
{
    public static GvasDocument Parse(byte[] decompressed)
    {
        if (decompressed.Length < 4 ||
            decompressed[0] != (byte)'G' ||
            decompressed[1] != (byte)'V' ||
            decompressed[2] != (byte)'A' ||
            decompressed[3] != (byte)'S')
        {
            return new GvasDocument
            {
                IsGvas = false,
                RawOriginalPayload = decompressed,
                HasParseWarning = true,
                ParseWarning = "Payload descompactado não inicia com magic 'GVAS'. Modo somente-leitura/byte-exact preservado."
            };
        }

        try
        {
            var offset = 4;
            var header = new GvasHeader
            {
                Magic = "GVAS",
                SaveGameVersion = GvasBinaryIo.ReadInt32(decompressed, ref offset),
                PackageVersion = GvasBinaryIo.ReadInt32(decompressed, ref offset),
                EngineMajor = GvasBinaryIo.ReadUInt16(decompressed, ref offset),
                EngineMinor = GvasBinaryIo.ReadUInt16(decompressed, ref offset),
                EnginePatch = GvasBinaryIo.ReadUInt16(decompressed, ref offset),
                EngineChangelist = GvasBinaryIo.ReadUInt32(decompressed, ref offset),
                EngineBranch = GvasBinaryIo.ReadFString(decompressed, ref offset),
                CustomVersionFormat = GvasBinaryIo.ReadInt32(decompressed, ref offset)
            };

            var customCount = GvasBinaryIo.ReadInt32(decompressed, ref offset);
            if (customCount < 0 || customCount > 10000)
            {
                throw new InvalidDataException($"Contagem inválida de CustomVersions: {customCount}");
            }

            for (var i = 0; i < customCount; i++)
            {
                var guid = new Guid(decompressed.AsSpan(offset, 16));
                offset += 16;
                var version = GvasBinaryIo.ReadInt32(decompressed, ref offset);
                header.CustomVersions.Add(new GvasCustomVersion(guid, version));
            }

            header.SaveGameClassName = GvasBinaryIo.ReadFString(decompressed, ref offset);
            header.RawHeaderBytes = decompressed[..offset];

            var properties = new List<GvasProperty>();
            while (offset < decompressed.Length)
            {
                var propStart = offset;
                var name = GvasBinaryIo.ReadFString(decompressed, ref offset);
                if (string.Equals(name, "None", StringComparison.Ordinal))
                {
                    var tail = decompressed[propStart..];
                    return new GvasDocument
                    {
                        IsGvas = true,
                        Header = header,
                        Properties = properties,
                        RawNoneTerminatorAndTail = tail,
                        RawOriginalPayload = decompressed
                    };
                }

                var typeName = GvasBinaryIo.ReadFString(decompressed, ref offset);
                var dataSize = GvasBinaryIo.ReadInt64(decompressed, ref offset);
                if (dataSize < 0 || dataSize > decompressed.Length)
                {
                    throw new InvalidDataException($"Tamanho inválido para propriedade '{name}': {dataSize}");
                }

                var arrayIndex = 0;
                var hasGuid = false;
                var propGuid = Guid.Empty;
                byte boolVal = 0;

                // Handle simple UE4 FPropertyTag metadata; complex headers (Struct/Array/Byte/Map/Set/Enum)
                // keep the remaining bytes intact via dataSize after skipping header extras.
                var valueStart = offset;
                switch (typeName)
                {
                    case "BoolProperty":
                        boolVal = decompressed[offset++];
                        hasGuid = decompressed[offset++] != 0;
                        if (hasGuid)
                        {
                            propGuid = new Guid(decompressed.AsSpan(offset, 16));
                            offset += 16;
                        }
                        valueStart = offset;
                        break;

                    case "IntProperty":
                    case "FloatProperty":
                    case "StrProperty":
                    case "NameProperty":
                    case "ObjectProperty":
                        hasGuid = decompressed[offset++] != 0;
                        if (hasGuid)
                        {
                            propGuid = new Guid(decompressed.AsSpan(offset, 16));
                            offset += 16;
                        }
                        valueStart = offset;
                        break;

                    case "StructProperty":
                        _ = GvasBinaryIo.ReadFString(decompressed, ref offset); // struct name
                        offset += 16; // struct guid
                        if (decompressed[offset++] != 0) offset += 16; // property guid
                        valueStart = offset;
                        break;

                    case "ArrayProperty":
                    case "SetProperty":
                    case "ByteProperty":
                    case "EnumProperty":
                        _ = GvasBinaryIo.ReadFString(decompressed, ref offset); // inner/enum type
                        if (decompressed[offset++] != 0) offset += 16;
                        valueStart = offset;
                        break;

                    case "MapProperty":
                        _ = GvasBinaryIo.ReadFString(decompressed, ref offset); // key type
                        _ = GvasBinaryIo.ReadFString(decompressed, ref offset); // val type
                        if (decompressed[offset++] != 0) offset += 16;
                        valueStart = offset;
                        break;

                    default:
                        if (decompressed[offset++] != 0) offset += 16;
                        valueStart = offset;
                        break;
                }

                var valueEnd = valueStart + (int)dataSize;
                if (valueEnd > decompressed.Length)
                {
                    throw new InvalidDataException($"Dados da propriedade '{name}' ({typeName}) excedem o buffer.");
                }

                var rawValue = decompressed[valueStart..valueEnd];
                var rawFull = decompressed[propStart..valueEnd];
                offset = valueEnd;

                properties.Add(new GvasProperty
                {
                    Name = name,
                    TypeName = typeName,
                    ArrayIndex = arrayIndex,
                    HasGuid = hasGuid,
                    PropertyGuid = propGuid,
                    BoolValue = boolVal,
                    RawValueBytes = rawValue,
                    RawFullBytes = rawFull,
                    IsDirty = false
                });
            }

            return new GvasDocument
            {
                IsGvas = true,
                Header = header,
                Properties = properties,
                RawNoneTerminatorAndTail = Array.Empty<byte>(),
                RawOriginalPayload = decompressed,
                HasParseWarning = true,
                ParseWarning = "Terminador 'None' não encontrado após lista de propriedades GVAS."
            };
        }
        catch (Exception ex)
        {
            return new GvasDocument
            {
                IsGvas = false,
                RawOriginalPayload = decompressed,
                HasParseWarning = true,
                ParseWarning = $"Parser GVAS entrou em modo fallback byte-exact: {ex.Message}"
            };
        }
    }
}

public static class GvasWriter
{
    public static byte[] Serialize(GvasDocument doc)
    {
        if (!doc.IsGvas || doc.Header is null)
        {
            return doc.RawOriginalPayload;
        }

        using var ms = new MemoryStream();
        ms.Write(doc.Header.RawHeaderBytes);

        foreach (var prop in doc.Properties)
        {
            if (!prop.IsDirty && prop.RawFullBytes.Length > 0)
            {
                ms.Write(prop.RawFullBytes);
                continue;
            }

            // Re-encode dirty property cleanly
            GvasBinaryIo.WriteFString(ms, prop.Name);
            GvasBinaryIo.WriteFString(ms, prop.TypeName);
            GvasBinaryIo.WriteInt64(ms, prop.RawValueBytes.LongLength);

            if (string.Equals(prop.TypeName, "BoolProperty", StringComparison.OrdinalIgnoreCase))
            {
                ms.WriteByte(prop.BoolValue);
            }

            ms.WriteByte(prop.HasGuid ? (byte)1 : (byte)0);
            if (prop.HasGuid)
            {
                ms.Write(prop.PropertyGuid.ToByteArray());
            }

            ms.Write(prop.RawValueBytes);
        }

        if (doc.RawNoneTerminatorAndTail.Length > 0)
        {
            ms.Write(doc.RawNoneTerminatorAndTail);
        }
        else
        {
            GvasBinaryIo.WriteFString(ms, "None");
        }

        return ms.ToArray();
    }
}
