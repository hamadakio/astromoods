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
        Assert.Equal((byte)0x48, compressed[AstroSaveContainer.HeaderSize]);
        Assert.Equal((byte)0x89, compressed[AstroSaveContainer.HeaderSize + 1]);

        var decoded = AstroSaveContainer.Read(compressed);
        Assert.Equal(payload, decoded.DecompressedPayload);
    }

    [Fact]
    public void AstroSaveContainer_CompressesWithAstroneer4KiBWindow_Header4889()
    {
        // Build >32 KiB payload with a 512-byte block repeated at distance 12,000 (>4 KiB window)
        var payload = new byte[40_960];
        var rng = new Random(42);
        rng.NextBytes(payload);
        var repeatedBlock = new byte[512];
        rng.NextBytes(repeatedBlock);
        Array.Copy(repeatedBlock, 0, payload, 0, repeatedBlock.Length);
        Array.Copy(repeatedBlock, 0, payload, 12_000, repeatedBlock.Length);

        var compressed = AstroSaveContainer.WriteBytes(payload, AstroSaveContainer.DefaultHeaderMagic);
        Assert.True(compressed.Length > AstroSaveContainer.HeaderSize + 6);
        Assert.Equal((byte)0x48, compressed[AstroSaveContainer.HeaderSize]);
        Assert.Equal((byte)0x89, compressed[AstroSaveContainer.HeaderSize + 1]);

        var strictDecoded = AstroSaveContainer.DecompressStrictWindow12(compressed.AsSpan(AstroSaveContainer.HeaderSize));
        Assert.Equal(payload, strictDecoded);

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

    private static byte[] BuildSyntheticV53Payload(
        double researchBytes,
        int itemAmount,
        byte[] tailBytes)
    {
        var names = new List<string>
        {
            "None",                       // 0
            "IntProperty",                // 1
            "DoubleProperty",             // 2
            "BoolProperty",               // 3
            "NameProperty",               // 4
            "StructProperty",             // 5
            "ArrayProperty",              // 6
            "CurrentPointBalance",        // 7
            "Amount",                     // 8
            "BackpackRail_C_1",           // 9
            "Slots",                      // 10
            "Item Slot 1",                // 11
            "Aux Slot Left",              // 12
            "Aux Slot Right",             // 13
            "RTG_T1_BP_C_1",              // 14
            "ItemComponent",              // 15
            "__MissionsManagerSingleton", // 16
            "CompletedMissions",          // 17
            "ActiveMissions",             // 18
            "AstroMissionState",          // 19
            "missionId",                  // 20
            "bPendingReward",             // 21
            "Hack010",                    // 22
            "Sylva_Base_01",              // 23
            "ResearchContainer_1"         // 24
        };

        using var ms = new MemoryStream();
        // GVAS header
        ms.Write(Encoding.ASCII.GetBytes("GVAS"));
        WriteInt32(ms, 2);
        WriteInt32(ms, 522);
        WriteUInt16(ms, 4);
        WriteUInt16(ms, 27);
        WriteUInt16(ms, 2);
        WriteUInt32(ms, 100);
        WriteFString(ms, "++UE4+Release-4.27");
        WriteInt32(ms, 3);
        WriteInt32(ms, 0); // 0 custom versions
        WriteFString(ms, "AstroSave");
        WriteFString(ms, "None");
        WriteInt32(ms, 0); // pad0
        WriteUInt32(ms, 53); // version1
        ms.WriteByte(0);     // flagByte
        WriteFString(ms, "/Game/Maps/Staging_T2");
        WriteUInt32(ms, 0);  // chunkFlag
        WriteUInt32(ms, 53); // version2

        // StringTable
        WriteInt64(ms, names.Count);
        for (var i = 1; i < names.Count; i++)
            WriteFString(ms, names[i]);

        // Records (5 total)
        WriteUInt32(ms, 5);

        void WriteRec(string objType, int nameIdx, byte saveFlags, int outerIdx, byte[] data, byte[] custom)
        {
            WriteFString(ms, objType);
            WriteInt32(ms, nameIdx);
            WriteUInt32(ms, 0);
            ms.WriteByte(saveFlags);
            WriteInt32(ms, outerIdx);
            WriteUInt32(ms, (uint)data.Length);
            if ((saveFlags & 4) != 0)
                WriteUInt32(ms, (uint)(data.Length + custom.Length));
            ms.Write(data);
            ms.Write(custom);
        }

        // [0] BackpackRail
        WriteRec("/Game/Items/BackpackRail.BackpackRail_C", 9, 2, -1, new byte[4], []);

        // [1] Backpack SlotsComponent (custom_data with 3 slots: Item Slot 1 occupied by rec [2], Aux L/R empty)
        using var slotCustom = new MemoryStream();
        WriteInt32(slotCustom, 3);
        // Item Slot 1 -> rec [2]
        WriteInt32(slotCustom, 11); WriteInt32(slotCustom, 1);
        WriteInt32(slotCustom, 2); WriteInt32(slotCustom, 1); slotCustom.WriteByte(0);
        WriteInt32(slotCustom, 1); WriteInt32(slotCustom, 0);
        // Aux Slot Left empty
        WriteInt32(slotCustom, 12); WriteInt32(slotCustom, 0);
        slotCustom.Write(new byte[8]);
        // Aux Slot Right empty
        WriteInt32(slotCustom, 13); WriteInt32(slotCustom, 0);
        slotCustom.Write(new byte[8]);
        WriteInt32(slotCustom, 0x145F); // trailing 4B remainder
        WriteRec("/Script/Astro.SlotsComponent", 10, 6, 0, new byte[8], slotCustom.ToArray());

        // [2] Slotted item actor (RTG)
        WriteRec("/Game/Components_Small/RTG_T1_BP.RTG_T1_BP_C", 14, 2, -1, new byte[4], []);

        // [3] Slotted item's ItemComponent with Amount IntProperty
        using var itemData = new MemoryStream();
        WriteInt32(itemData, 8); // Amount
        WriteInt32(itemData, 1); // IntProperty
        WriteInt64(itemData, 4);
        itemData.WriteByte(0);
        WriteInt32(itemData, itemAmount);
        WriteInt32(itemData, 0); // None
        WriteRec("/Script/Astro.ItemComponent", 15, 2, 2, itemData.ToArray(), []);

        // [4] ResearchProgressionComponentContainer (with CurrentPointBalance DoubleProperty)
        using var resData = new MemoryStream();
        WriteInt32(resData, 7); // CurrentPointBalance
        WriteInt32(resData, 2); // DoubleProperty
        WriteInt64(resData, 8);
        resData.WriteByte(0);
        Span<byte> dbl = stackalloc byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(dbl, researchBytes);
        resData.Write(dbl);
        WriteInt32(resData, 0); // None
        WriteRec("/Script/Astro.ResearchProgressionComponentContainer", 24, 2, -1, resData.ToArray(), []);

        ms.Write(tailBytes);
        return ms.ToArray();
    }

    private static byte[] BuildSyntheticV53WithMissions(byte[] tailBytes)
    {
        var names = new List<string>
        {
            "None",                       // 0
            "NameProperty",               // 1
            "BoolProperty",               // 2
            "StructProperty",             // 3
            "ArrayProperty",              // 4
            "__MissionsManagerSingleton", // 5
            "CompletedMissions",          // 6
            "ActiveMissions",             // 7
            "AstroMissionState",          // 8
            "missionId",                  // 9
            "bPendingReward",             // 10
            "Hack010",                    // 11
            "Sylva_Base_01"               // 12
        };

        byte[] BuildMissionElem(int idNameIdx, bool pending)
        {
            using var e = new MemoryStream();
            WriteInt32(e, 9); WriteInt32(e, 1); WriteInt64(e, 4); e.WriteByte(0); WriteInt32(e, idNameIdx);
            WriteInt32(e, 10); WriteInt32(e, 2); WriteInt64(e, 0); e.WriteByte(pending ? (byte)1 : (byte)0); e.WriteByte(0);
            WriteInt32(e, 0); // None
            return e.ToArray();
        }

        byte[] BuildMissionArray(int arrPropNameIdx, byte[] elem)
        {
            using var arr = new MemoryStream();
            WriteInt32(arr, 1); // count
            WriteInt32(arr, arrPropNameIdx);
            WriteInt32(arr, 3); // StructProperty
            WriteInt64(arr, elem.Length);
            WriteInt32(arr, 8); // AstroMissionState
            arr.Write(new byte[16]); // guid
            arr.WriteByte(0); // hasGuid
            arr.Write(elem);
            return arr.ToArray();
        }

        using var ms = new MemoryStream();
        ms.Write(Encoding.ASCII.GetBytes("GVAS"));
        WriteInt32(ms, 2); WriteInt32(ms, 522);
        WriteUInt16(ms, 4); WriteUInt16(ms, 27); WriteUInt16(ms, 2); WriteUInt32(ms, 100);
        WriteFString(ms, "++UE4+Release-4.27");
        WriteInt32(ms, 3); WriteInt32(ms, 0);
        WriteFString(ms, "AstroSave"); WriteFString(ms, "None");
        WriteInt32(ms, 0); WriteUInt32(ms, 53); ms.WriteByte(0);
        WriteFString(ms, "/Game/Maps/Staging_T2");
        WriteUInt32(ms, 0); WriteUInt32(ms, 53);

        WriteInt64(ms, names.Count);
        for (var i = 1; i < names.Count; i++) WriteFString(ms, names[i]);

        var compArr = BuildMissionArray(6, BuildMissionElem(11, false));
        var actArr = BuildMissionArray(7, BuildMissionElem(12, true));
        using var mmData = new MemoryStream();
        WriteInt32(mmData, 6); WriteInt32(mmData, 4); WriteInt64(mmData, compArr.Length); WriteInt32(mmData, 3); mmData.WriteByte(0); mmData.Write(compArr);
        WriteInt32(mmData, 7); WriteInt32(mmData, 4); WriteInt64(mmData, actArr.Length); WriteInt32(mmData, 3); mmData.WriteByte(0); mmData.Write(actArr);
        WriteInt32(mmData, 0); // None
        var mmBytes = mmData.ToArray();

        WriteUInt32(ms, 1);
        WriteFString(ms, "/Script/Astro.AstroMissionsManager");
        WriteInt32(ms, 5); WriteUInt32(ms, 0); ms.WriteByte(2); WriteInt32(ms, -1);
        WriteUInt32(ms, (uint)mmBytes.Length);
        ms.Write(mmBytes);
        ms.Write(tailBytes);
        return ms.ToArray();
    }

    [Fact]
    public void V53Codec_RoundTripsByteExact_AndEditsBackpackBytesAndMissions()
    {
        var tail = Encoding.UTF8.GetBytes("OPAQUE_TAIL_ACTOR_RECORDS_12345");
        var rawV53 = BuildSyntheticV53Payload(4321.0, 69300, tail);
        Assert.True(AstroSaveV53Codec.TryParse(rawV53, out var doc));
        Assert.NotNull(doc);

        // Byte-exact SHA-256 round trip when untouched
        var reserialized = AstroSaveV53Codec.Serialize(doc);
        Assert.Equal(SHA256.HashData(rawV53), SHA256.HashData(reserialized));

        var catalog = new ItemCatalogService();
        var mapper = new AstroSaveV53Mapper(catalog);
        var bp = mapper.ToBackpackState(doc, "C:\\SYLVA.savegame", 1, false);
        Assert.Equal(4321, bp.Vitals.ResearchBytes);
        var slot0 = bp.Slots.Single(s => s.SlotId == "main_0");
        Assert.True(slot0.Occupied);
        Assert.Equal("qt_rtg", slot0.ItemId);
        Assert.Equal(50, slot0.Amount); // 69300 / 138600 = 50%

        Assert.True(mapper.WriteResearchBytes(doc, 98765));
        Assert.True(mapper.SetSlotItemAmount(doc, "main_0", 1.0));
        Assert.True(mapper.RemoveSlotItem(doc, "main_0"));

        var editedBytes = AstroSaveV53Codec.Serialize(doc);
        Assert.True(AstroSaveV53Codec.TryParse(editedBytes, out var reloaded));
        Assert.NotNull(reloaded);
        Assert.Equal(98765, mapper.ReadResearchBytes(reloaded));
        Assert.False(mapper.ToBackpackState(reloaded, "C:\\SYLVA.savegame", 2, false).Slots.Single(s => s.SlotId == "main_0").Occupied);
        Assert.EndsWith("OPAQUE_TAIL_ACTOR_RECORDS_12345", Encoding.UTF8.GetString(reloaded.RawPostObjectsTail));

        // Mission move Active -> Completed
        var mRaw = BuildSyntheticV53WithMissions(tail);
        Assert.True(AstroSaveV53Codec.TryParse(mRaw, out var mDoc));
        Assert.NotNull(mDoc);
        Assert.Equal(SHA256.HashData(mRaw), SHA256.HashData(AstroSaveV53Codec.Serialize(mDoc)));

        var mBefore = mapper.ReadMissions(mDoc);
        Assert.Equal(1, mBefore.ActiveCount);
        Assert.Equal(1, mBefore.CompletedCount);

        Assert.True(mapper.CompleteMission(mDoc, "Sylva_Base_01"));
        var mAfterBytes = AstroSaveV53Codec.Serialize(mDoc);
        Assert.True(AstroSaveV53Codec.TryParse(mAfterBytes, out var mReloaded));
        Assert.NotNull(mReloaded);
        var mAfter = mapper.ReadMissions(mReloaded);
        Assert.Equal(0, mAfter.ActiveCount);
        Assert.Equal(2, mAfter.CompletedCount);
    }

    [Fact]
    public void V53Codec_ReadOnlySmokeTest_OnRealLocalSaves_IfPresent()
    {
        var steamDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Astro", "Saved", "SaveGames");
        if (!Directory.Exists(steamDir)) return;

        var catalog = new ItemCatalogService();
        var mapper = new AstroSaveV53Mapper(catalog);

        foreach (var file in Directory.EnumerateFiles(steamDir, "*.savegame"))
        {
            var container = AstroSaveContainer.ReadFromFile(file);
            Assert.True(AstroSaveV53Codec.TryParse(container.DecompressedPayload, out var doc), $"Failed to parse real save: {file}");
            Assert.NotNull(doc);

            // Verify 100% SHA-256 byte-exact round-trip in memory (read-only!)
            var reserialized = AstroSaveV53Codec.Serialize(doc);
            Assert.Equal(SHA256.HashData(container.DecompressedPayload), SHA256.HashData(reserialized));

            var bp = mapper.ToBackpackState(doc, file, 1, false);
            var missions = mapper.ReadMissions(doc, file);
            Assert.True(bp.Slots.Count == 13);
            Assert.True(missions.TotalCount >= 0);

            // Verify strict 4 KiB window recompression in memory on smaller real saves (never touches disk)
            if (container.DecompressedPayload.Length < 5_000_000)
            {
                var recompressed = AstroSaveContainer.WriteBytes(container.DecompressedPayload, container.HeaderPrefix12);
                Assert.Equal((byte)0x48, recompressed[AstroSaveContainer.HeaderSize]);
                Assert.Equal((byte)0x89, recompressed[AstroSaveContainer.HeaderSize + 1]);
                var strictRoundTrip = AstroSaveContainer.DecompressStrictWindow12(recompressed.AsSpan(AstroSaveContainer.HeaderSize));
                Assert.Equal(SHA256.HashData(container.DecompressedPayload), SHA256.HashData(strictRoundTrip));
            }
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
