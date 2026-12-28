using Microsoft.AspNetCore.SignalR;

namespace AstroInventory.WebApi.Hubs;

public sealed class InventoryHub : Hub
{
    public const string HubPath = "/hubs/inventory";
}
