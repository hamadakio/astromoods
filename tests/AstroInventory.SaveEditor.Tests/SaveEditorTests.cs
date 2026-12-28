using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using AstroInventory.Core.Models;
using AstroInventory.Core.Services;
using AstroInventory.SaveEditor;
using AstroInventory.SaveEditor.Backup;
using AstroInventory.SaveEditor.Binary;

namespace AstroInventory.SaveEditor.Tests;

public sealed class SaveEditorTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"astro_save_{Guid.NewGuid():N}");

    private static byte[] BuildSyntheticGvasPayload(int researchBytes, byte[] tailBytes)
    {
        using var ms = new MemoryStream();
        ms.Write(Encoding.ASCII.GetBytes("GVAS"));
        WriteInt32(ms, 2);   // SaveGameVersion
        WriteInt32(ms, 522); // PackageVersion
        WriteUInt16(ms, 4);  // EngineMajor
        WriteUInt16(ms, 27); // EngineMinor
        WriteUInt16(ms, 2);  // EnginePatch
        WriteUInt32(ms, 123456);
        WriteFString(ms, "++UE4+Release-4.27");
        WriteInt32(ms, 3);   // CustomVersionFormat
        WriteInt32(ms, 1);   // 1 CustomVersion
        ms.Write(Guid.Parse("11111111-2222-3333-4444-555555555555").ToByteArray());
        WriteInt32(ms, 7);
        WriteFString(ms, "/Script/Astro.AstroSave");

        // Property: CurrentResearchPointBalance (IntProperty)
        WriteFString(ms, "CurrentResearchPointBalance");
        WriteFString(ms, "IntProperty");
        WriteInt64(ms, 4);
        ms.WriteByte(0); // no guid
        WriteInt32(ms, researchBytes);

        // Property: WorldSeed (IntProperty) — must stay untouched
        WriteFString(ms, "WorldSeed");
        WriteFString(ms, "IntProperty");
        WriteInt64(ms, 4);
        ms.WriteByte(0);
        WriteInt32(ms, 987654321);

        // Terminator "None" + opaque world binary tail
        WriteFString(ms, "None");
        ms.Write(tailBytes);
        return ms.ToArray();
    }

    private static void WriteInt32(Stream s, int v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(b, v);
        s.Write(b);
    }

    private static void WriteUInt32(Stream s, uint v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        s.Write(b);
    }

    private static void WriteUInt16(Stream s, ushort v)
    {
        Span<byte> b = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(b, v);
        s.Write(b);
    }

    private static void WriteInt64(Stream s, long v)
    {
        Span<byte> b = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(b, v);
        s.Write(b);
    }

    private static void WriteFString(Stream s, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value);
        WriteInt32(s, bytes.Length + 1);
        s.Write(bytes);
        s.WriteByte(0);
    }

    [Fact]
    public void AstroSaveContainer_RoundTripsHeaderAndZLibPayload()
    {
        var payload = BuildSyntheticGvasPayload(1234, [0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02]);
        var compressed = AstroSaveContainer.WriteBytes(payload, AstroSaveContainer.DefaultHeaderMagic);

        Assert.True(compressed.AsSpan(0, 12).SequenceEqual(AstroSaveContainer.DefaultHeaderMagic));
        Assert.Equal((uint)payload.Length, BinaryPrimitives.ReadUInt32LittleEndian(compressed.AsSpan(12, 4)));

        var decoded = AstroSaveContainer.Read(compressed);
        Assert.Equal(payload, decoded.DecompressedPayload);
    }

    [Fact]
    public void GvasCodec_PreservesByteExactSha256_WhenUnmodified()
    {
        var tail = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        var original = BuildSyntheticGvasPayload(5000, tail);
        var originalHash = Convert.ToHexString(SHA256.HashData(original));

        var doc = GvasReader.Parse(original);
        Assert.True(doc.IsGvas);
        Assert.Equal(2, doc.Properties.Count);

        var reserialized = GvasWriter.Serialize(doc);
        var newHash = Convert.ToHexString(SHA256.HashData(reserialized));
        Assert.Equal(originalHash, newHash);
    }

    [Fact]
    public async Task SaveBackupService_CreatesTimestampedBackup_AndRestoresExactBytes()
    {
        Directory.CreateDirectory(_tempDir);
        var savePath = Path.Combine(_tempDir, "SYLVA_MAIN.savegame");
        var backupDir = Path.Combine(_tempDir, "backups");
        var backupService = new SaveBackupService(backupDir);

        var originalBytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        await File.WriteAllBytesAsync(savePath, originalBytes);

        var bak = await backupService.CreateBackupAsync(savePath, "Antes da edição");
        Assert.Matches(@"^SYLVA_MAIN_\d{8}_\d{6}\.bak$", bak.BackupFileName);
        Assert.True(File.Exists(bak.FullPath));

        await File.WriteAllBytesAsync(savePath, [9, 9, 9, 9]);
        await backupService.RestoreBackupAsync(savePath, bak.FullPath);

        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(savePath));
        var list = await backupService.ListBackupsAsync(savePath);
        Assert.True(list.Count >= 2); // original + safety pre-restore backup
    }

    [Fact]
    public async Task OfflineProvider_EditsBytesAndSlots_CreatesAutoBackup_AndPreservesTail()
    {
        Directory.CreateDirectory(_tempDir);
        var savePath = Path.Combine(_tempDir, "TEST_WORLD.savegame");
        var backupDir = Path.Combine(_tempDir, "backups");
        var tail = Encoding.UTF8.GetBytes("UNTOUCHED_TERRAIN_VOXEL_SLICE_0xCAFEBABE");
        var payload = BuildSyntheticGvasPayload(1000, tail);
        AstroSaveContainer.WriteAtomicValidated(savePath, payload, AstroSaveContainer.DefaultHeaderMagic);

        var catalog = new ItemCatalogService();
        var backupService = new SaveBackupService(backupDir);
        var provider = new OfflineSaveInventoryProvider(catalog, backupService);

        var loaded = await provider.LoadSaveAsync(savePath);
        Assert.Equal(1000, loaded.Vitals.ResearchBytes);

        await provider.SpawnItemAsync(new SpawnItemRequest
        {
            ItemId = "qt_rtg",
            Target = SpawnTarget.BackpackSlot,
            SlotId = "aux_right"
        });
        await provider.ExecuteUtilityAsync(new UtilityActionRequest
        {
            Action = UtilityActionType.SetBytes,
            NumericValue = 75000
        });
        Assert.True(provider.HasUnsavedChanges);

        var (saveResult, backup) = await provider.SaveChangesAsync();
        Assert.True(saveResult.Success);
        Assert.NotNull(backup);
        Assert.True(File.Exists(backup.FullPath));

        // Reload and verify persisted edits AND untouched binary tail
        var reloaded = await provider.LoadSaveAsync(savePath);
        Assert.Equal(75000, reloaded.Vitals.ResearchBytes);
        Assert.Equal("qt_rtg", reloaded.Slots.Single(s => s.SlotId == "aux_right").ItemId);

        var container = AstroSaveContainer.ReadFromFile(savePath);
        Assert.EndsWith(Encoding.UTF8.GetString(tail), Encoding.UTF8.GetString(container.DecompressedPayload));

        // Verify untouched WorldSeed property remained intact
        var doc = GvasReader.Parse(container.DecompressedPayload);
        Assert.Equal(987654321, doc.FindProperty("WorldSeed")!.ReadInt32());
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
