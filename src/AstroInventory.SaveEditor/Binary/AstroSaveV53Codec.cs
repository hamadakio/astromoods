using System.Buffers.Binary;
using System.Text;

namespace AstroInventory.SaveEditor.Binary;

public sealed class AstroSaveObjectRecord
{
    public int Index { get; set; }
    public string ObjectType { get; set; } = string.Empty;
    public int NameIndex { get; set; }
    public uint Flags { get; set; }
    public byte SaveFlags { get; set; }
    public int OuterObjectIndex { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public byte[] CustomData { get; set; } = Array.Empty<byte>();
    public byte[] RawRecordBytes { get; set; } = Array.Empty<byte>();
    public bool IsDirty { get; set; }
}

public sealed class AstroSaveV53Document
{
    public uint AstroSaveVersion { get; set; }
    public string LevelName { get; set; } = string.Empty;
    public byte[] RawPreStringTableBytes { get; set; } = Array.Empty<byte>();
    public byte[] RawStringTableBytes { get; set; } = Array.Empty<byte>();
    public List<string> Names { get; set; } = new();
    public bool StringTableDirty { get; set; }
    public List<AstroSaveObjectRecord> Records { get; set; } = new();
    public byte[] RawPostObjectsTail { get; set; } = Array.Empty<byte>();

    public int FindNameIndex(string name)
    {
        for (var i = 0; i < Names.Count; i++)
        {
            if (string.Equals(Names[i], name, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    public int GetOrAddNameIndex(string name)
    {
        var idx = FindNameIndex(name);
        if (idx >= 0) return idx;
        Names.Add(name);
        StringTableDirty = true;
        return Names.Count - 1;
    }

    public string GetName(int index) =>
        index >= 0 && index < Names.Count ? Names[index] : $"#{index}";
}

public static class AstroSaveV53Codec
{
    public static bool TryParse(byte[] decompressed, out AstroSaveV53Document? document)
    {
        document = null;
        if (decompressed.Length < 64 ||
            decompressed[0] != (byte)'G' ||
            decompressed[1] != (byte)'V' ||
            decompressed[2] != (byte)'A' ||
            decompressed[3] != (byte)'S')
        {
            return false;
        }

        try
        {
            var offset = 4;
            _ = GvasBinaryIo.ReadInt32(decompressed, ref offset); // SaveGameVersion
            _ = GvasBinaryIo.ReadInt32(decompressed, ref offset); // PackageVersion
            _ = GvasBinaryIo.ReadUInt16(decompressed, ref offset); // EngineMajor
            _ = GvasBinaryIo.ReadUInt16(decompressed, ref offset); // EngineMinor
            _ = GvasBinaryIo.ReadUInt16(decompressed, ref offset); // EnginePatch
            _ = GvasBinaryIo.ReadUInt32(decompressed, ref offset); // EngineChangelist
            _ = GvasBinaryIo.ReadFString(decompressed, ref offset); // EngineBranch
            _ = GvasBinaryIo.ReadInt32(decompressed, ref offset); // CustomVersionFormat

            var customCount = GvasBinaryIo.ReadInt32(decompressed, ref offset);
            if (customCount < 0 || customCount > 10000) return false;
            offset += customCount * 20;

            var saveClass = GvasBinaryIo.ReadFString(decompressed, ref offset);
            var endTag = GvasBinaryIo.ReadFString(decompressed, ref offset);
            if (!string.Equals(saveClass, "AstroSave", StringComparison.Ordinal) ||
                !string.Equals(endTag, "None", StringComparison.Ordinal))
            {
                return false;
            }

            _ = GvasBinaryIo.ReadInt32(decompressed, ref offset); // pad0
            var version1 = GvasBinaryIo.ReadUInt32(decompressed, ref offset);
            _ = decompressed[offset++]; // flagByte
            var levelName = GvasBinaryIo.ReadFString(decompressed, ref offset);
            _ = GvasBinaryIo.ReadUInt32(decompressed, ref offset); // chunkFlag
            var version2 = GvasBinaryIo.ReadUInt32(decompressed, ref offset);

            var strTableStart = offset;
            var strCount = GvasBinaryIo.ReadInt64(decompressed, ref offset);
            if (strCount < 1 || strCount > 5_000_000) return false;

            var names = new List<string>((int)Math.Min(strCount, 100_000)) { "None" };
            for (long i = 0; i < strCount - 1; i++)
            {
                names.Add(GvasBinaryIo.ReadFString(decompressed, ref offset));
            }
            var strTableEnd = offset;

            var objCount = GvasBinaryIo.ReadUInt32(decompressed, ref offset);
            if (objCount > 5_000_000) return false;

            var records = new List<AstroSaveObjectRecord>((int)Math.Min(objCount, 100_000));
            for (uint i = 0; i < objCount; i++)
            {
                var recStart = offset;
                var objType = GvasBinaryIo.ReadFString(decompressed, ref offset);
                var nameIdx = GvasBinaryIo.ReadInt32(decompressed, ref offset);
                var flags = GvasBinaryIo.ReadUInt32(decompressed, ref offset);
                var saveFlags = decompressed[offset++];
                var outerIdx = GvasBinaryIo.ReadInt32(decompressed, ref offset);
                var customDataOffset = GvasBinaryIo.ReadUInt32(decompressed, ref offset);
                uint totalSize = 0;
                if ((saveFlags & 4) != 0)
                {
                    totalSize = GvasBinaryIo.ReadUInt32(decompressed, ref offset);
                }

                if (offset + customDataOffset > decompressed.Length)
                    return false;

                var data = decompressed.AsSpan(offset, (int)customDataOffset).ToArray();
                offset += (int)customDataOffset;

                byte[] customData = Array.Empty<byte>();
                if (totalSize > 0)
                {
                    if (totalSize < customDataOffset) return false;
                    var customLen = (int)(totalSize - customDataOffset);
                    if (offset + customLen > decompressed.Length) return false;
                    customData = decompressed.AsSpan(offset, customLen).ToArray();
                    offset += customLen;
                }

                var rawRec = decompressed.AsSpan(recStart, offset - recStart).ToArray();
                records.Add(new AstroSaveObjectRecord
                {
                    Index = (int)i,
                    ObjectType = objType,
                    NameIndex = nameIdx,
                    Flags = flags,
                    SaveFlags = saveFlags,
                    OuterObjectIndex = outerIdx,
                    Data = data,
                    CustomData = customData,
                    RawRecordBytes = rawRec,
                    IsDirty = false
                });
            }

            document = new AstroSaveV53Document
            {
                AstroSaveVersion = version2 != 0 ? version2 : version1,
                LevelName = levelName,
                RawPreStringTableBytes = decompressed.AsSpan(0, strTableStart).ToArray(),
                RawStringTableBytes = decompressed.AsSpan(strTableStart, strTableEnd - strTableStart).ToArray(),
                Names = names,
                StringTableDirty = false,
                Records = records,
                RawPostObjectsTail = decompressed.AsSpan(offset).ToArray()
            };
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static byte[] Serialize(AstroSaveV53Document doc)
    {
        using var ms = new MemoryStream();
        ms.Write(doc.RawPreStringTableBytes);

        if (!doc.StringTableDirty && doc.RawStringTableBytes.Length > 0)
        {
            ms.Write(doc.RawStringTableBytes);
        }
        else
        {
            GvasBinaryIo.WriteInt64(ms, doc.Names.Count);
            for (var i = 1; i < doc.Names.Count; i++)
            {
                GvasBinaryIo.WriteFString(ms, doc.Names[i]);
            }
        }

        Span<byte> countBuf = stackalloc byte[4];
        Span<byte> u32 = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(countBuf, (uint)doc.Records.Count);
        ms.Write(countBuf);

        foreach (var rec in doc.Records)
        {
            if (!rec.IsDirty && rec.RawRecordBytes.Length > 0)
            {
                ms.Write(rec.RawRecordBytes);
                continue;
            }

            GvasBinaryIo.WriteFString(ms, rec.ObjectType);
            GvasBinaryIo.WriteInt32(ms, rec.NameIndex);
            BinaryPrimitives.WriteUInt32LittleEndian(u32, rec.Flags);
            ms.Write(u32);
            ms.WriteByte(rec.SaveFlags);
            GvasBinaryIo.WriteInt32(ms, rec.OuterObjectIndex);
            BinaryPrimitives.WriteUInt32LittleEndian(u32, (uint)rec.Data.Length);
            ms.Write(u32);
            if ((rec.SaveFlags & 4) != 0)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(u32, (uint)(rec.Data.Length + rec.CustomData.Length));
                ms.Write(u32);
            }
            ms.Write(rec.Data);
            if (rec.CustomData.Length > 0)
            {
                ms.Write(rec.CustomData);
            }
        }

        ms.Write(doc.RawPostObjectsTail);
        return ms.ToArray();
    }
}

public sealed class IndexedPropertyEntry
{
    public int NameIndex { get; set; }
    public string Name { get; set; } = string.Empty;
    public int TypeIndex { get; set; }
    public string TypeName { get; set; } = string.Empty;
    public int HeaderStartOffset { get; set; }
    public int SizeFieldOffset { get; set; }
    public int PayloadStartOffset { get; set; }
    public int PayloadLength { get; set; }
    public int EndOffset { get; set; }
    public byte[] TagHeaderBytes { get; set; } = Array.Empty<byte>();
    public byte[] PayloadBytes { get; set; } = Array.Empty<byte>();
}

public static class AstroIndexedPropertyCodec
{
    public static bool TryReadProperties(
        byte[] data,
        AstroSaveV53Document doc,
        int startOffset,
        out List<IndexedPropertyEntry> props,
        out int endOffset)
    {
        props = new List<IndexedPropertyEntry>();
        endOffset = startOffset;
        var pos = startOffset;

        while (pos + 4 <= data.Length)
        {
            var propStart = pos;
            var nameIdx = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos, 4));
            pos += 4;
            if (nameIdx == 0 || string.Equals(doc.GetName(nameIdx), "None", StringComparison.Ordinal))
            {
                endOffset = pos;
                return true;
            }

            if (pos + 4 + 8 > data.Length) return false;
            var typeIdx = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos, 4));
            pos += 4;
            var sizeFieldOffset = pos;
            var payloadSize = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(pos, 8));
            pos += 8;

            var name = doc.GetName(nameIdx);
            var typeName = doc.GetName(typeIdx);
            if (payloadSize < 0 || payloadSize > data.Length) return false;

            switch (typeName)
            {
                case "BoolProperty":
                    if (pos + 2 > data.Length) return false;
                    pos += 1; // bool byte
                    if (data[pos++] != 0) pos += 16;
                    break;

                case "StructProperty":
                    if (pos + 4 + 16 + 1 > data.Length) return false;
                    pos += 4 + 16; // struct name idx + guid
                    if (data[pos++] != 0) pos += 16;
                    break;

                case "ArrayProperty":
                case "SetProperty":
                case "ByteProperty":
                case "EnumProperty":
                    if (pos + 4 + 1 > data.Length) return false;
                    pos += 4; // inner / enum type idx
                    if (data[pos++] != 0) pos += 16;
                    break;

                case "MapProperty":
                    if (pos + 8 + 1 > data.Length) return false;
                    pos += 8; // key & val type idx
                    if (data[pos++] != 0) pos += 16;
                    break;

                default:
                    if (pos + 1 > data.Length) return false;
                    if (data[pos++] != 0) pos += 16;
                    break;
            }

            var payloadStart = pos;
            var payloadEnd = payloadStart + (int)payloadSize;
            if (payloadEnd > data.Length) return false;

            props.Add(new IndexedPropertyEntry
            {
                NameIndex = nameIdx,
                Name = name,
                TypeIndex = typeIdx,
                TypeName = typeName,
                HeaderStartOffset = propStart,
                SizeFieldOffset = sizeFieldOffset,
                PayloadStartOffset = payloadStart,
                PayloadLength = (int)payloadSize,
                EndOffset = payloadEnd,
                TagHeaderBytes = data.AsSpan(propStart, payloadStart - propStart).ToArray(),
                PayloadBytes = data.AsSpan(payloadStart, (int)payloadSize).ToArray()
            });
            pos = payloadEnd;
        }

        return false;
    }

    public static int FindPropertyEndInData(byte[] data, AstroSaveV53Document doc, string propertyName, string? expectedType = null)
    {
        var targetNameIdx = doc.FindNameIndex(propertyName);
        if (targetNameIdx <= 0) return -1;
        var expectedTypeIdx = expectedType is not null ? doc.FindNameIndex(expectedType) : -1;

        for (var i = 0; i <= data.Length - 16; i++)
        {
            var ni = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i, 4));
            if (ni != targetNameIdx) continue;
            var ti = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i + 4, 4));
            if (expectedTypeIdx > 0 && ti != expectedTypeIdx) continue;
            var sz = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(i + 8, 8));
            if (sz < 0 || sz > data.Length) continue;
            return i;
        }
        return -1;
    }

    public static int? ReadIntPropertyByScan(byte[] data, AstroSaveV53Document doc, string propertyName)
    {
        var off = FindPropertyEndInData(data, doc, propertyName, "IntProperty");
        if (off < 0 || off + 17 + 4 > data.Length) return null;
        var hasGuid = data[off + 16];
        var valOff = off + 17 + (hasGuid != 0 ? 16 : 0);
        if (valOff + 4 > data.Length) return null;
        return BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(valOff, 4));
    }

    public static bool WriteIntPropertyByScan(byte[] data, AstroSaveV53Document doc, string propertyName, int value)
    {
        var off = FindPropertyEndInData(data, doc, propertyName, "IntProperty");
        if (off < 0 || off + 17 + 4 > data.Length) return false;
        var hasGuid = data[off + 16];
        var valOff = off + 17 + (hasGuid != 0 ? 16 : 0);
        if (valOff + 4 > data.Length) return false;
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(valOff, 4), value);
        return true;
    }

    public static double? ReadDoublePropertyByScan(byte[] data, AstroSaveV53Document doc, string propertyName)
    {
        var off = FindPropertyEndInData(data, doc, propertyName, "DoubleProperty");
        if (off < 0 || off + 17 + 8 > data.Length) return null;
        var hasGuid = data[off + 16];
        var valOff = off + 17 + (hasGuid != 0 ? 16 : 0);
        if (valOff + 8 > data.Length) return null;
        return BinaryPrimitives.ReadDoubleLittleEndian(data.AsSpan(valOff, 8));
    }

    public static bool WriteDoublePropertyByScan(byte[] data, AstroSaveV53Document doc, string propertyName, double value)
    {
        var off = FindPropertyEndInData(data, doc, propertyName, "DoubleProperty");
        if (off < 0 || off + 17 + 8 > data.Length) return false;
        var hasGuid = data[off + 16];
        var valOff = off + 17 + (hasGuid != 0 ? 16 : 0);
        if (valOff + 8 > data.Length) return false;
        BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(valOff, 8), value);
        return true;
    }

    public static string? ReadObjectPropertyNameByScan(byte[] data, AstroSaveV53Document doc, string propertyName)
    {
        var off = FindPropertyEndInData(data, doc, propertyName, "ObjectProperty");
        if (off < 0 || off + 17 + 4 > data.Length) return null;
        var hasGuid = data[off + 16];
        var valOff = off + 17 + (hasGuid != 0 ? 16 : 0);
        if (valOff + 4 > data.Length) return null;
        var objIdx = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(valOff, 4));
        if (objIdx < 0)
        {
            // Negative indices often reference imports or string-table entries in UE4
            return null;
        }
        if (objIdx < doc.Names.Count)
        {
            var candidate = doc.Names[objIdx];
            if (candidate.Contains("/Game/", StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    public static string ReadFStringOrNameValue(byte[] buf, int offset, int length, AstroSaveV53Document doc, string typeName)
    {
        if (typeName == "NameProperty" && length >= 4)
        {
            var ni = BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(offset, 4));
            return doc.GetName(ni);
        }
        if (typeName == "StrProperty" && length >= 4)
        {
            var p = offset;
            return GvasBinaryIo.ReadFString(buf.AsSpan(0, offset + length), ref p);
        }
        return string.Empty;
    }
}
