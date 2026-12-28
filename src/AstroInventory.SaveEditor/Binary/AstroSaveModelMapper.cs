using System.Text.Json;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;

namespace AstroInventory.SaveEditor.Binary;

public sealed class AstroSaveModelMapper
{
    private const string SlotPropertyPrefix = "AstroInventorySlot_";
    private static readonly string[] BytesPropertyNames =
    [
        "CurrentResearchPointBalance",
        "ResearchPointBalance",
        "ResearchBytes"
    ];

    private sealed class SerializedSlotPayload
    {
        public string? ItemId { get; set; }
        public string? DisplayName { get; set; }
        public string? BlueprintPath { get; set; }
        public string? ItemTypePath { get; set; }
        public int Amount { get; set; }
        public int MaxAmount { get; set; } = 1;
        public bool IsStackableOrPartial { get; set; }
        public double? CanisterFillRatio { get; set; }
    }

    private readonly IItemCatalogService _catalog;

    public AstroSaveModelMapper(IItemCatalogService catalog)
    {
        _catalog = catalog;
    }

    public BackpackState ToBackpackState(GvasDocument doc, string savePath, long snapshotId, bool hasUnsavedChanges)
    {
        var slots = SlotDefinitions.CreateEmptySlots();
        var researchBytes = 0;

        if (doc.IsGvas)
        {
            var bytesProp = doc.FindProperty(BytesPropertyNames);
            if (bytesProp is not null)
            {
                researchBytes = bytesProp.TypeName switch
                {
                    "FloatProperty" => (int)Math.Round(bytesProp.ReadFloat()),
                    _ => bytesProp.ReadInt32()
                };
            }

            foreach (var slot in slots)
            {
                var prop = doc.FindProperty(SlotPropertyPrefix + slot.SlotId);
                if (prop is null || !string.Equals(prop.TypeName, "StrProperty", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var rawJson = prop.ReadFString();
                if (string.IsNullOrWhiteSpace(rawJson)) continue;

                try
                {
                    var entry = JsonSerializer.Deserialize<SerializedSlotPayload>(rawJson);
                    if (entry is null || string.IsNullOrWhiteSpace(entry.ItemId)) continue;

                    var catalogItem = _catalog.GetById(entry.ItemId)
                        ?? _catalog.FindByAssetPath(entry.ItemTypePath)
                        ?? _catalog.FindByAssetPath(entry.BlueprintPath);

                    slot.Occupied = true;
                    slot.ItemId = entry.ItemId;
                    slot.DisplayName = entry.DisplayName ?? catalogItem?.NamePt ?? entry.ItemId;
                    slot.BlueprintPath = entry.BlueprintPath ?? catalogItem?.BlueprintPath;
                    slot.ItemTypePath = entry.ItemTypePath ?? catalogItem?.ItemTypePath;
                    slot.Amount = entry.Amount;
                    slot.MaxAmount = entry.MaxAmount > 0 ? entry.MaxAmount : (catalogItem?.MaxAmount ?? 1);
                    slot.IsStackableOrPartial = entry.IsStackableOrPartial || (catalogItem?.IsStackable ?? false);
                    slot.CanisterFillRatio = entry.CanisterFillRatio;
                }
                catch
                {
                    // Skip malformed slot property gracefully
                }
            }
        }

        var note = doc.HasParseWarning
            ? doc.ParseWarning
            : doc.IsGvas && doc.Header is not null
                ? $"GVAS v{doc.Header.SaveGameVersion} • UE {doc.Header.EngineMajor}.{doc.Header.EngineMinor}.{doc.Header.EnginePatch} • {doc.Properties.Count} prop(s) • {doc.RawOriginalPayload.Length:N0} bytes descomprimidos."
                : "Save carregado em modo byte-exact.";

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

    public static void WriteBytesBalance(GvasDocument doc, int newBytes)
    {
        var clamped = Math.Max(0, newBytes);
        var existing = doc.FindProperty(BytesPropertyNames);
        if (existing is not null)
        {
            if (string.Equals(existing.TypeName, "FloatProperty", StringComparison.OrdinalIgnoreCase))
            {
                existing.SetFloat(clamped);
            }
            else
            {
                existing.SetInt32(clamped);
            }
            return;
        }

        doc.SetOrAddIntProperty("CurrentResearchPointBalance", clamped);
    }

    public static void WriteSlot(GvasDocument doc, SlotState slot)
    {
        var propName = SlotPropertyPrefix + slot.SlotId;
        if (!slot.Occupied || string.IsNullOrWhiteSpace(slot.ItemId))
        {
            doc.RemoveProperty(propName);
            return;
        }

        var payload = new SerializedSlotPayload
        {
            ItemId = slot.ItemId,
            DisplayName = slot.DisplayName,
            BlueprintPath = slot.BlueprintPath,
            ItemTypePath = slot.ItemTypePath,
            Amount = slot.Amount,
            MaxAmount = slot.MaxAmount,
            IsStackableOrPartial = slot.IsStackableOrPartial,
            CanisterFillRatio = slot.CanisterFillRatio
        };

        doc.SetOrAddStrProperty(propName, JsonSerializer.Serialize(payload));
    }
}
