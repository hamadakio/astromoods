using System.Text.Json.Serialization;

namespace AstroInventory.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OperationMode
{
    Demo,
    Realtime,
    Offline
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SlotGroup
{
    Main,
    Aux,
    TerrainTool
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemCategory
{
    NaturalResource,
    RefinedResource,
    AtmosphericResource,
    CompositeResource,
    Tool,
    Augment,
    WidgetModule,
    Canister,
    PowerModule,
    Machine,
    PrinterBase,
    Storage,
    Vehicle
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ConnectionHealth
{
    Disconnected,
    Stale,
    Connected
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UtilityActionType
{
    RefillOxygen,
    RefillPower,
    SetBytes,
    AddBytes
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SpawnTarget
{
    BackpackSlot,
    FirstFreeSlot,
    NearPlayer
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SaveSourcePlatform
{
    Steam,
    XboxWgs,
    Manual
}
