using System.Text.Json;
using System.Text.Json.Serialization;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Services;
using AstroInventory.RealtimeBridge;
using AstroInventory.RealtimeBridge.Options;
using AstroInventory.SaveEditor;
using AstroInventory.SaveEditor.Backup;
using AstroInventory.SaveEditor.Discovery;
using AstroInventory.WebApi.Endpoints;
using AstroInventory.WebApi.Hubs;
using AstroInventory.WebApi.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddSignalR().AddJsonProtocol(options =>
{
    options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// Core services
builder.Services.AddSingleton<IItemCatalogService, ItemCatalogService>();
builder.Services.AddSingleton<IMissionCatalogService, MissionCatalogService>();
builder.Services.AddSingleton<IPresetRepository, JsonPresetRepository>();
builder.Services.AddSingleton<IAssemblyRepository, JsonAssemblyRepository>();
builder.Services.AddSingleton<MockInventoryProvider>();

// Realtime Bridge (UE4SS)
builder.Services.AddSingleton(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    var opts = new BridgeOptions();
    var ipcOverride = cfg["AstroInventory:IpcDirectory"];
    if (!string.IsNullOrWhiteSpace(ipcOverride))
    {
        opts.IpcDirectory = ipcOverride;
    }
    if (int.TryParse(cfg["AstroInventory:CommandAckTimeoutMs"], out var ackMs) && ackMs > 0)
        opts.CommandAckTimeoutMs = ackMs;
    if (int.TryParse(cfg["AstroInventory:HeartbeatOnlineThresholdSeconds"], out var onlineSec) && onlineSec > 0)
        opts.HeartbeatOnlineThresholdSeconds = onlineSec;
    if (int.TryParse(cfg["AstroInventory:HeartbeatStaleThresholdSeconds"], out var staleSec) && staleSec > 0)
        opts.HeartbeatStaleThresholdSeconds = staleSec;
    return opts;
});
builder.Services.AddSingleton<RealtimeInventoryProvider>();

// Offline Save Editor
builder.Services.AddSingleton<SaveDiscoveryService>();
builder.Services.AddSingleton<SaveBackupService>();
builder.Services.AddSingleton<OfflineSaveInventoryProvider>();

// Session coordinator
builder.Services.AddSingleton<InventorySessionService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHub<InventoryHub>(InventoryHub.HubPath);
app.MapAstroInventoryEndpoints();

app.Run();

public partial class Program { }
