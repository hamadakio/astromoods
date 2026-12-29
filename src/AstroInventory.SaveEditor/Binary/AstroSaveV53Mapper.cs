using System.Buffers.Binary;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;

namespace AstroInventory.SaveEditor.Binary;

public sealed class AstroSaveV53Mapper
{
    private const double FullnessScale = 138600.0;

    private static readonly Dictionary<string, string> BackpackSlotMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Aux Slot Left"] = "aux_left",
        ["Aux Slot Right"] = "aux_right",
        ["Item Slot 1"] = "main_0",
        ["Item Slot 2"] = "main_1",
        ["Item Slot 3"] = "main_2",
        ["Item Slot 4"] = "main_3",
        ["Item Slot 5"] = "main_4",
        ["Item Slot 6"] = "main_5",
        ["Item Slot 7"] = "main_6",
        ["Item Slot 8"] = "main_7"
    };

    private static readonly Dictionary<string, string> ToolSlotMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AugmentSlot1"] = "tool_0",
        ["AugmentSlot2"] = "tool_1",
        ["AugmentSlot3"] = "tool_2"
    };

    private sealed class ParsedSlotItem
    {
        public int ObjectIndex { get; set; }
        public int SubslotValue { get; set; }
        public byte Flag { get; set; }
    }

    private sealed class ParsedSlot
    {
        public int NameIndex { get; set; }
        public string Name { get; set; } = string.Empty;
        public List<ParsedSlotItem> Items { get; set; } = new();
        public byte[] Trailing8 { get; set; } = new byte[8];
    }

    private sealed class ParsedSlotsComponentData
    {
        public List<ParsedSlot> Slots { get; set; } = new();
        public byte[] Remainder { get; set; } = Array.Empty<byte>();
    }

    private readonly IItemCatalogService _catalog;

    public AstroSaveV53Mapper(IItemCatalogService catalog)
    {
        _catalog = catalog;
    }

    public BackpackState ToBackpackState(AstroSaveV53Document doc, string savePath, long snapshotId, bool hasUnsavedChanges)
    {
        var slots = SlotDefinitions.CreateEmptySlots();
        var researchBytes = ReadResearchBytes(doc);

        var (bpSlotsRec, toolSlotsRec) = FindBackpackAndToolSlots(doc);
        if (bpSlotsRec is not null && TryParseSlotsCustomData(bpSlotsRec.CustomData, doc, out var bpData))
        {
            foreach (var rawSlot in bpData.Slots)
            {
                if (!BackpackSlotMap.TryGetValue(rawSlot.Name, out var canonicalId))
                    continue;

                if (rawSlot.Items.Count == 0) continue;
                var slotState = slots.FirstOrDefault(s => s.SlotId == canonicalId);
                if (slotState is not null)
                {
                    PopulateSlotState(doc, slotState, rawSlot.Items[0].ObjectIndex);
                }
            }
        }

        if (toolSlotsRec is not null && TryParseSlotsCustomData(toolSlotsRec.CustomData, doc, out var toolData))
        {
            foreach (var rawSlot in toolData.Slots)
            {
                if (!ToolSlotMap.TryGetValue(rawSlot.Name, out var canonicalId))
                    continue;

                if (rawSlot.Items.Count == 0) continue;
                var slotState = slots.FirstOrDefault(s => s.SlotId == canonicalId);
                if (slotState is not null)
                {
                    PopulateSlotState(doc, slotState, rawSlot.Items[0].ObjectIndex);
                }
            }
        }

        var missions = ReadMissions(doc, savePath);
        var note = $"Save v{doc.AstroSaveVersion} • {doc.LevelName} • {doc.Records.Count:N0} objetos • {missions.ActiveCount} missão(ões) ativa(s), {missions.CompletedCount} concluída(s).";

        return new BackpackState
        {
            Mode = OperationMode.Offline,
            SnapshotId = snapshotId,
            CapturedAtUtc = DateTimeOffset.UtcNow,
            World = new WorldContext
            {
                InGameplay = false,
                SaveName = Path.GetFileNameWithoutExtension(savePath),
                SourcePath = savePath
            },
            Vitals = new PlayerVitals
            {
                OxygenRatio = 1.0,
                PowerRatio = 1.0,
                ResearchBytes = researchBytes
            },
            Slots = slots,
            HasUnsavedChanges = hasUnsavedChanges,
            DiagnosticNote = note
        };
    }

    public int ReadResearchBytes(AstroSaveV53Document doc)
    {
        var rec = doc.Records.FirstOrDefault(r =>
            r.ObjectType.Contains("ResearchProgressionComponentContainer", StringComparison.OrdinalIgnoreCase));
        if (rec is null) return 0;

        var balance = AstroIndexedPropertyCodec.ReadDoublePropertyByScan(rec.Data, doc, "CurrentPointBalance");
        return balance.HasValue && double.IsFinite(balance.Value)
            ? Math.Max(0, (int)Math.Round(balance.Value))
            : 0;
    }

    public bool WriteResearchBytes(AstroSaveV53Document doc, int newBytes)
    {
        var rec = doc.Records.FirstOrDefault(r =>
            r.ObjectType.Contains("ResearchProgressionComponentContainer", StringComparison.OrdinalIgnoreCase));
        if (rec is null) return false;

        var clamped = Math.Max(0, newBytes);
        if (!AstroIndexedPropertyCodec.WriteDoublePropertyByScan(rec.Data, doc, "CurrentPointBalance", clamped))
            return false;

        rec.IsDirty = true;
        return true;
    }

    public bool RemoveSlotItem(AstroSaveV53Document doc, string canonicalSlotId)
    {
        var (bpSlotsRec, toolSlotsRec) = FindBackpackAndToolSlots(doc);
        string? rawSlotName;
        AstroSaveObjectRecord? targetRec;

        if (canonicalSlotId.StartsWith("tool_", StringComparison.OrdinalIgnoreCase))
        {
            targetRec = toolSlotsRec;
            rawSlotName = ToolSlotMap.FirstOrDefault(kv => kv.Value == canonicalSlotId).Key;
        }
        else
        {
            targetRec = bpSlotsRec;
            rawSlotName = BackpackSlotMap.FirstOrDefault(kv => kv.Value == canonicalSlotId).Key;
        }

        if (targetRec is null || string.IsNullOrEmpty(rawSlotName))
            return false;

        if (!TryParseSlotsCustomData(targetRec.CustomData, doc, out var parsed))
            return false;

        var slot = parsed.Slots.FirstOrDefault(s => string.Equals(s.Name, rawSlotName, StringComparison.OrdinalIgnoreCase));
        if (slot is null) return false;

        slot.Items.Clear();
        slot.Trailing8 = new byte[8];
        targetRec.CustomData = SerializeSlotsCustomData(parsed);
        targetRec.IsDirty = true;
        return true;
    }

    public bool SetSlotItemAmount(AstroSaveV53Document doc, string canonicalSlotId, double fillRatio)
    {
        var itemObjIdx = FindSlottedItemObjectIndex(doc, canonicalSlotId);
        if (itemObjIdx < 0) return false;

        var itemComp = FindChildComponent(doc, itemObjIdx, "ItemComponent");
        if (itemComp is null) return false;

        var rawAmount = (int)Math.Round(Math.Clamp(fillRatio, 0.0, 1.0) * FullnessScale);
        if (!AstroIndexedPropertyCodec.WriteIntPropertyByScan(itemComp.Data, doc, "Amount", rawAmount))
            return false;

        itemComp.IsDirty = true;
        return true;
    }

    public MissionsSnapshot ReadMissions(AstroSaveV53Document doc, string? savePath = null)
    {
        var mm = FindMissionsManager(doc);
        var result = new List<MissionInfo>();
        if (mm is null)
        {
            return new MissionsSnapshot
            {
                Mode = OperationMode.Offline,
                DiagnosticNote = "AstroMissionsManager não encontrado neste save."
            };
        }

        if (AstroIndexedPropertyCodec.TryReadProperties(mm.Data, doc, 0, out var rootProps, out _))
        {
            foreach (var prop in rootProps)
            {
                if (prop.Name == "CompletedMissions" && prop.TypeName == "ArrayProperty")
                {
                    foreach (var m in ParseMissionArrayElements(prop.PayloadBytes, doc, MissionStatus.Completed))
                        result.Add(m.Info);
                }
                else if (prop.Name == "ActiveMissions" && prop.TypeName == "ArrayProperty")
                {
                    foreach (var m in ParseMissionArrayElements(prop.PayloadBytes, doc, MissionStatus.Active))
                        result.Add(m.Info);
                }
            }
        }

        var ordered = result
            .OrderBy(m => m.Status == MissionStatus.Active ? 0 : 1)
            .ThenBy(m => m.MissionId)
            .ToList();

        return new MissionsSnapshot
        {
            Mode = OperationMode.Offline,
            Missions = ordered,
            ActiveCount = ordered.Count(m => m.Status == MissionStatus.Active),
            CompletedCount = ordered.Count(m => m.Status == MissionStatus.Completed),
            TotalCount = ordered.Count,
            DiagnosticNote = savePath is not null
                ? $"Missões lidas de {Path.GetFileName(savePath)} (lembre-se de salvar após alterações)."
                : null
        };
    }

    public bool CompleteMission(AstroSaveV53Document doc, string missionId)
    {
        var mm = FindMissionsManager(doc);
        if (mm is null) return false;
        if (!AstroIndexedPropertyCodec.TryReadProperties(mm.Data, doc, 0, out var rootProps, out var rootEndOffset))
            return false;

        var activeProp = rootProps.FirstOrDefault(p => p.Name == "ActiveMissions" && p.TypeName == "ArrayProperty");
        var completedProp = rootProps.FirstOrDefault(p => p.Name == "CompletedMissions" && p.TypeName == "ArrayProperty");
        if (activeProp is null) return false;

        if (!TrySplitMissionArray(activeProp.PayloadBytes, doc, out var activeHeader, out var activeElems))
            return false;

        var targetIdx = activeElems.FindIndex(e => string.Equals(e.MissionId, missionId, StringComparison.OrdinalIgnoreCase));
        if (targetIdx < 0) return false;

        var movedElem = activeElems[targetIdx];
        activeElems.RemoveAt(targetIdx);
        activeProp.PayloadBytes = RebuildMissionArrayPayload(activeHeader, activeElems.Select(e => e.RawBytes).ToList());

        if (completedProp is not null &&
            TrySplitMissionArray(completedProp.PayloadBytes, doc, out var compHeader, out var compElems))
        {
            if (!compElems.Any(e => string.Equals(e.MissionId, missionId, StringComparison.OrdinalIgnoreCase)))
            {
                compElems.Add(movedElem);
            }
            completedProp.PayloadBytes = RebuildMissionArrayPayload(compHeader, compElems.Select(e => e.RawBytes).ToList());
        }
        else
        {
            // Create CompletedMissions ArrayProperty cloning ActiveMissions's inner StructProperty header
            var compNameIdx = doc.GetOrAddNameIndex("CompletedMissions");
            var arrTypeIdx = doc.GetOrAddNameIndex("ArrayProperty");
            var structTypeIdx = doc.GetOrAddNameIndex("StructProperty");

            var newTag = new byte[4 + 4 + 8 + 4 + 1];
            BinaryPrimitives.WriteInt32LittleEndian(newTag.AsSpan(0, 4), compNameIdx);
            BinaryPrimitives.WriteInt32LittleEndian(newTag.AsSpan(4, 4), arrTypeIdx);
            BinaryPrimitives.WriteInt32LittleEndian(newTag.AsSpan(16, 4), structTypeIdx);
            newTag[20] = 0;

            var clonedHeader = (byte[])activeHeader.Clone();
            BinaryPrimitives.WriteInt32LittleEndian(clonedHeader.AsSpan(4, 4), compNameIdx);

            rootProps.Insert(0, new IndexedPropertyEntry
            {
                NameIndex = compNameIdx,
                Name = "CompletedMissions",
                TypeIndex = arrTypeIdx,
                TypeName = "ArrayProperty",
                TagHeaderBytes = newTag,
                PayloadBytes = RebuildMissionArrayPayload(clonedHeader, new List<byte[]> { movedElem.RawBytes })
            });
        }

        // Re-serialize mm.Data preserving exact original None terminator & trailing bytes
        using var ms = new MemoryStream();
        foreach (var prop in rootProps)
        {
            var tag = (byte[])prop.TagHeaderBytes.Clone();
            BinaryPrimitives.WriteInt64LittleEndian(tag.AsSpan(8, 8), prop.PayloadBytes.LongLength);
            ms.Write(tag);
            ms.Write(prop.PayloadBytes);
        }
        var tailStart = Math.Max(0, rootEndOffset - 4);
        ms.Write(mm.Data.AsSpan(tailStart));
        mm.Data = ms.ToArray();
        mm.IsDirty = true;
        return true;
    }

    public bool ClaimMissionReward(AstroSaveV53Document doc, string missionId)
    {
        var mm = FindMissionsManager(doc);
        if (mm is null) return false;
        if (!AstroIndexedPropertyCodec.TryReadProperties(mm.Data, doc, 0, out var rootProps, out var claimEndOffset))
            return false;

        var pendingIdx = doc.FindNameIndex("bPendingReward");
        var boolTypeIdx = doc.FindNameIndex("BoolProperty");
        if (pendingIdx <= 0 || boolTypeIdx <= 0) return false;

        var modified = false;
        foreach (var prop in rootProps.Where(p => p.Name is "CompletedMissions" or "ActiveMissions"))
        {
            if (!TrySplitMissionArray(prop.PayloadBytes, doc, out var header, out var elems))
                continue;

            var changedThisArr = false;
            foreach (var elem in elems)
            {
                if (!string.Equals(elem.MissionId, missionId, StringComparison.OrdinalIgnoreCase))
                    continue;

                var bOff = AstroIndexedPropertyCodec.FindPropertyEndInData(elem.RawBytes, doc, "bPendingReward", "BoolProperty");
                if (bOff >= 0 && bOff + 17 < elem.RawBytes.Length)
                {
                    elem.RawBytes[bOff + 16] = 0; // set bPendingReward = false
                    changedThisArr = true;
                    modified = true;
                }
            }

            if (changedThisArr)
            {
                prop.PayloadBytes = RebuildMissionArrayPayload(header, elems.Select(e => e.RawBytes).ToList());
            }
        }

        if (!modified) return false;

        using var ms = new MemoryStream();
        foreach (var prop in rootProps)
        {
            var tag = (byte[])prop.TagHeaderBytes.Clone();
            BinaryPrimitives.WriteInt64LittleEndian(tag.AsSpan(8, 8), prop.PayloadBytes.LongLength);
            ms.Write(tag);
            ms.Write(prop.PayloadBytes);
        }
        var claimTailStart = Math.Max(0, claimEndOffset - 4);
        ms.Write(mm.Data.AsSpan(claimTailStart));
        mm.Data = ms.ToArray();
        mm.IsDirty = true;
        return true;
    }

    private sealed class RawMissionElement
    {
        public string MissionId { get; set; } = string.Empty;
        public byte[] RawBytes { get; set; } = Array.Empty<byte>();
        public MissionInfo Info { get; set; } = new();
    }

    private static List<RawMissionElement> ParseMissionArrayElements(byte[] arrayPayload, AstroSaveV53Document doc, MissionStatus status)
    {
        if (!TrySplitMissionArray(arrayPayload, doc, out _, out var elems))
            return new();

        foreach (var e in elems)
        {
            e.Info.Status = status;
        }
        return elems;
    }

    private static bool TrySplitMissionArray(
        byte[] arrayPayload,
        AstroSaveV53Document doc,
        out byte[] headerBytes,
        out List<RawMissionElement> elements)
    {
        headerBytes = Array.Empty<byte>();
        elements = new();

        // Format: int32 count, then StructProperty tag header (nameIdx 4 + typeIdx 4 + size 8 + structNameIdx 4 + guid 16 + hasGuid 1 = 37 bytes)
        if (arrayPayload.Length < 4 + 37)
            return false;

        var count = BinaryPrimitives.ReadInt32LittleEndian(arrayPayload.AsSpan(0, 4));
        if (count < 0 || count > 5000) return false;

        var pos = 4;
        var hasGuid = arrayPayload[pos + 36];
        var headerLen = 4 + 37 + (hasGuid != 0 ? 16 : 0);
        if (headerLen > arrayPayload.Length) return false;

        headerBytes = arrayPayload.AsSpan(0, headerLen).ToArray();
        pos = headerLen;

        for (var i = 0; i < count; i++)
        {
            var elemStart = pos;
            if (!AstroIndexedPropertyCodec.TryReadProperties(arrayPayload, doc, pos, out var props, out var elemEnd))
                return false;

            var rawBytes = arrayPayload.AsSpan(elemStart, elemEnd - elemStart).ToArray();
            var info = new MissionInfo();
            foreach (var p in props)
            {
                switch (p.Name)
                {
                    case "missionId":
                        info.MissionId = AstroIndexedPropertyCodec.ReadFStringOrNameValue(p.PayloadBytes, 0, p.PayloadLength, doc, p.TypeName);
                        info.Title = FormatMissionTitle(info.MissionId);
                        break;
                    case "Event":
                        info.EventName = AstroIndexedPropertyCodec.ReadFStringOrNameValue(p.PayloadBytes, 0, p.PayloadLength, doc, p.TypeName);
                        break;
                    case "ThemeName":
                        info.ThemeName = AstroIndexedPropertyCodec.ReadFStringOrNameValue(p.PayloadBytes, 0, p.PayloadLength, doc, p.TypeName);
                        break;
                    case "bPendingReward":
                        if (p.TagHeaderBytes.Length >= 17)
                            info.HasPendingReward = p.TagHeaderBytes[16] != 0;
                        break;
                }
            }

            if (string.IsNullOrEmpty(info.MissionId))
                info.MissionId = $"mission_{i}";
            if (string.IsNullOrEmpty(info.Title))
                info.Title = info.MissionId;

            elements.Add(new RawMissionElement
            {
                MissionId = info.MissionId,
                RawBytes = rawBytes,
                Info = info
            });
            pos = elemEnd;
        }

        return true;
    }

    private static byte[] RebuildMissionArrayPayload(byte[] headerBytes, List<byte[]> elementRawList)
    {
        var totalElementsBytes = elementRawList.Sum(b => b.LongLength);
        var header = (byte[])headerBytes.Clone();
        // header[0..3] = count, header[12..19] = inner StructProperty size
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0, 4), elementRawList.Count);
        BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(12, 8), totalElementsBytes);

        using var ms = new MemoryStream(header.Length + (int)totalElementsBytes);
        ms.Write(header);
        foreach (var el in elementRawList)
        {
            ms.Write(el);
        }
        return ms.ToArray();
    }

    private static string FormatMissionTitle(string missionId) =>
        string.IsNullOrWhiteSpace(missionId)
            ? "Missão"
            : missionId.Replace('_', ' ');

    private (AstroSaveObjectRecord? BackpackSlots, AstroSaveObjectRecord? ToolSlots) FindBackpackAndToolSlots(AstroSaveV53Document doc)
    {
        var bp = doc.Records.FirstOrDefault(r => r.ObjectType.Contains("BackpackRail", StringComparison.OrdinalIgnoreCase));
        if (bp is null) return (null, null);

        var bpSlots = FindChildComponent(doc, bp.Index, "SlotsComponent");
        AstroSaveObjectRecord? toolSlots = null;

        // Try following Controlled Slot Right from backpack slots
        if (bpSlots is not null && TryParseSlotsCustomData(bpSlots.CustomData, doc, out var bpData))
        {
            var ctrl = bpData.Slots.FirstOrDefault(s =>
                string.Equals(s.Name, "Controlled Slot Right", StringComparison.OrdinalIgnoreCase) && s.Items.Count > 0);
            if (ctrl is not null)
            {
                var toolObjIdx = ctrl.Items[0].ObjectIndex;
                toolSlots = FindChildComponent(doc, toolObjIdx, "SlotsComponent");
            }
        }

        if (toolSlots is null)
        {
            var deform = doc.Records.FirstOrDefault(r => r.ObjectType.Contains("SmallDeform", StringComparison.OrdinalIgnoreCase));
            if (deform is not null)
            {
                toolSlots = FindChildComponent(doc, deform.Index, "SlotsComponent");
            }
        }

        return (bpSlots, toolSlots);
    }

    private int FindSlottedItemObjectIndex(AstroSaveV53Document doc, string canonicalSlotId)
    {
        var (bpSlots, toolSlots) = FindBackpackAndToolSlots(doc);
        var isTool = canonicalSlotId.StartsWith("tool_", StringComparison.OrdinalIgnoreCase);
        var rec = isTool ? toolSlots : bpSlots;
        var map = isTool ? ToolSlotMap : BackpackSlotMap;
        var rawName = map.FirstOrDefault(kv => kv.Value == canonicalSlotId).Key;

        if (rec is null || string.IsNullOrEmpty(rawName)) return -1;
        if (!TryParseSlotsCustomData(rec.CustomData, doc, out var parsed)) return -1;

        var slot = parsed.Slots.FirstOrDefault(s => string.Equals(s.Name, rawName, StringComparison.OrdinalIgnoreCase));
        return slot is not null && slot.Items.Count > 0 ? slot.Items[0].ObjectIndex : -1;
    }

    private static AstroSaveObjectRecord? FindChildComponent(AstroSaveV53Document doc, int parentObjIndex, string typeContains) =>
        doc.Records.FirstOrDefault(r =>
            r.OuterObjectIndex == parentObjIndex &&
            r.ObjectType.Contains(typeContains, StringComparison.OrdinalIgnoreCase));

    private static AstroSaveObjectRecord? FindMissionsManager(AstroSaveV53Document doc) =>
        doc.Records.FirstOrDefault(r => r.ObjectType.Contains("AstroMissionsManager", StringComparison.OrdinalIgnoreCase));

    private void PopulateSlotState(AstroSaveV53Document doc, SlotState slot, int itemObjIdx)
    {
        if (itemObjIdx < 0 || itemObjIdx >= doc.Records.Count) return;
        var actorRec = doc.Records[itemObjIdx];
        var itemComp = FindChildComponent(doc, itemObjIdx, "ItemComponent");

        string? itemTypePath = null;
        string? storedSubItemTypePath = null;
        int? rawAmount = null;

        if (itemComp is not null)
        {
            itemTypePath = AstroIndexedPropertyCodec.ReadObjectPropertyNameByScan(itemComp.Data, doc, "ItemType");
            storedSubItemTypePath = AstroIndexedPropertyCodec.ReadObjectPropertyNameByScan(itemComp.Data, doc, "storedSubItemType");
            rawAmount = AstroIndexedPropertyCodec.ReadIntPropertyByScan(itemComp.Data, doc, "Amount");
        }

        var catalogItem = _catalog.FindByAssetPath(itemTypePath)
            ?? _catalog.FindByAssetPath(actorRec.ObjectType);

        var isPartial = catalogItem?.IsStackable == true ||
                        catalogItem?.Category == ItemCategory.Canister ||
                        (rawAmount.HasValue && rawAmount.Value > 0 && rawAmount.Value < (int)FullnessScale);

        double? ratio = null;
        var displayAmount = 1;
        var maxAmount = 1;

        if (isPartial && rawAmount.HasValue)
        {
            ratio = Math.Clamp(rawAmount.Value / FullnessScale, 0.0, 1.0);
            displayAmount = (int)Math.Round(ratio.Value * 100);
            maxAmount = 100;
        }

        var shortBp = ExtractShortClassName(actorRec.ObjectType);
        var displayName = catalogItem?.NamePt ?? shortBp;
        if (!string.IsNullOrWhiteSpace(storedSubItemTypePath))
        {
            var sub = _catalog.FindByAssetPath(storedSubItemTypePath);
            var subName = sub?.NamePt ?? ExtractShortClassName(storedSubItemTypePath);
            displayName = $"{displayName} ({subName})";
        }

        slot.Occupied = true;
        slot.ItemId = catalogItem?.Id;
        slot.DisplayName = displayName;
        slot.BlueprintPath = actorRec.ObjectType;
        slot.ItemTypePath = itemTypePath ?? catalogItem?.ItemTypePath;
        slot.StoredSubItemTypePath = storedSubItemTypePath;
        slot.Amount = displayAmount;
        slot.MaxAmount = maxAmount;
        slot.IsStackableOrPartial = isPartial;
        slot.CanisterFillRatio = ratio;
    }

    private static string ExtractShortClassName(string fullPath)
    {
        var dot = fullPath.LastIndexOf('.');
        var s = dot >= 0 && dot < fullPath.Length - 1 ? fullPath[(dot + 1)..] : fullPath;
        if (s.EndsWith("_C", StringComparison.OrdinalIgnoreCase)) s = s[..^2];
        return s.Replace('_', ' ');
    }

    private static bool TryParseSlotsCustomData(byte[] customData, AstroSaveV53Document doc, out ParsedSlotsComponentData parsed)
    {
        parsed = new ParsedSlotsComponentData();
        if (customData.Length < 4) return false;

        try
        {
            var pos = 0;
            var slotCount = BinaryPrimitives.ReadInt32LittleEndian(customData.AsSpan(pos, 4));
            pos += 4;
            if (slotCount < 0 || slotCount > 512) return false;

            for (var i = 0; i < slotCount; i++)
            {
                if (pos + 8 > customData.Length) return false;
                var nameIdx = BinaryPrimitives.ReadInt32LittleEndian(customData.AsSpan(pos, 4));
                pos += 4;
                var itemCount = BinaryPrimitives.ReadInt32LittleEndian(customData.AsSpan(pos, 4));
                pos += 4;
                if (itemCount < 0 || itemCount > 128) return false;

                var items = new List<ParsedSlotItem>(itemCount);
                for (var k = 0; k < itemCount; k++)
                {
                    if (pos + 9 > customData.Length) return false;
                    items.Add(new ParsedSlotItem
                    {
                        ObjectIndex = BinaryPrimitives.ReadInt32LittleEndian(customData.AsSpan(pos, 4)),
                        SubslotValue = BinaryPrimitives.ReadInt32LittleEndian(customData.AsSpan(pos + 4, 4)),
                        Flag = customData[pos + 8]
                    });
                    pos += 9;
                }

                if (pos + 8 > customData.Length) return false;
                var trailing8 = customData.AsSpan(pos, 8).ToArray();
                pos += 8;

                parsed.Slots.Add(new ParsedSlot
                {
                    NameIndex = nameIdx,
                    Name = doc.GetName(nameIdx),
                    Items = items,
                    Trailing8 = trailing8
                });
            }

            parsed.Remainder = pos < customData.Length
                ? customData.AsSpan(pos).ToArray()
                : Array.Empty<byte>();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static byte[] SerializeSlotsCustomData(ParsedSlotsComponentData parsed)
    {
        using var ms = new MemoryStream();
        GvasBinaryIo.WriteInt32(ms, parsed.Slots.Count);
        foreach (var slot in parsed.Slots)
        {
            GvasBinaryIo.WriteInt32(ms, slot.NameIndex);
            GvasBinaryIo.WriteInt32(ms, slot.Items.Count);
            foreach (var item in slot.Items)
            {
                GvasBinaryIo.WriteInt32(ms, item.ObjectIndex);
                GvasBinaryIo.WriteInt32(ms, item.SubslotValue);
                ms.WriteByte(item.Flag);
            }
            ms.Write(slot.Trailing8);
        }
        if (parsed.Remainder.Length > 0)
        {
            ms.Write(parsed.Remainder);
        }
        return ms.ToArray();
    }
}
