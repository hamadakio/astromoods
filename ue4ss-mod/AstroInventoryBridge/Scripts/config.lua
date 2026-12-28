-- AstroInventoryBridge Configuration
local localAppData = os.getenv("LOCALAPPDATA") or "."

return {
    modVersion = "0.1.0",
    ipcDirectory = localAppData .. "\\AstroInventory\\ipc",
    pollIntervalMs = 200,
    heartbeatIntervalMs = 1000,
    statePublishIntervalMs = 500
}
