-- AstroInventoryBridge UE4SS Mod Entry Point
local config = require("config")
local ipc = require("ipc")
local reader = require("backpack_reader")
local spawner = require("item_spawner")
local missions = require("missions_manager")
local assemblies = require("assembly_spawner")

local commandsPath = config.ipcDirectory .. "\\commands.json"
local statePath = config.ipcDirectory .. "\\state.json"
local heartbeatPath = config.ipcDirectory .. "\\heartbeat.json"
local missionsCatalogPath = config.ipcDirectory .. "\\missions-catalog.json"

ipc.ensure_dir(config.ipcDirectory)

local lastProcessedSequence = 0
local lastProcessedCommandId = nil
local snapshotId = 0
local lastAck = nil
local cachedMissions = {}
local ticksSinceHeartbeat = 999
local ticksSinceState = 999
local ticksSinceMissions = 9999
local apiMode = (type(LoopInGameThreadWithDelay) == "function")
    and "LoopInGameThreadWithDelay"
    or "LoopAsync+ExecuteInGameThread"

local function seed_initial_command_marker()
    local existing = ipc.read_json(commandsPath)
    if existing and type(existing.sequence) == "number" then
        lastProcessedSequence = existing.sequence
        if type(existing.commands) == "table" and existing.commands[1] and existing.commands[1].commandId then
            lastProcessedCommandId = existing.commands[1].commandId
        end
        print(string.format("[AstroInventoryBridge] Ignorando comando antigo na inicializacao (seq=%d)\n",
            lastProcessedSequence))
    end
end
pcall(seed_initial_command_marker)

print(string.format("[AstroInventoryBridge] v%s iniciado | API: %s | IPC: %s\n",
    config.modVersion, apiMode, config.ipcDirectory))

local MISSION_ACTIONS = {
    CompleteMission = true,
    ActivateMission = true,
    ClaimMissionReward = true,
    CompleteAllMissions = true
}

local function dispatch_command(cmd, pawn)
    if MISSION_ACTIONS[cmd.action] then
        local res = missions.execute_command(cmd, pawn)
        ticksSinceMissions = 9999 -- refresh missions list immediately
        return res
    elseif cmd.action == "SpawnAssembly" then
        return assemblies.spawn_assembly(cmd, pawn)
    elseif cmd.action == "RefreshState" then
        pcall(missions.export_catalog_if_needed, missionsCatalogPath, ipc, true)
        ticksSinceMissions = 9999
        return spawner.execute_command(cmd)
    else
        return spawner.execute_command(cmd)
    end
end

local function tick_on_game_thread()
    local isSettled, pawn = reader.is_gameplay_settled()

    -- 1) Poll incoming commands.json (detect new command by sequence OR commandId change)
    local envelope = ipc.read_json(commandsPath)
    if envelope and type(envelope.sequence) == "number" and type(envelope.commands) == "table" and #envelope.commands > 0 then
        local firstCmdId = envelope.commands[1].commandId
        local isNew = (envelope.sequence ~= lastProcessedSequence)
            or (firstCmdId ~= nil and firstCmdId ~= lastProcessedCommandId)

        if isNew then
            lastProcessedSequence = envelope.sequence
            lastProcessedCommandId = firstCmdId
            local results = {}
            for _, cmd in ipairs(envelope.commands) do
                if not isSettled and cmd.action ~= "RefreshState" then
                    results[#results + 1] = {
                        commandId = cmd.commandId or "",
                        success = false,
                        message = "Aguardando carregamento completo do mundo/mochila no Astroneer.",
                        errorCode = "NOT_IN_GAMEPLAY"
                    }
                else
                    local ok, res = pcall(dispatch_command, cmd, pawn)
                    if ok and res then
                        results[#results + 1] = res
                    else
                        local errMsg = tostring(res)
                        print("[AstroInventoryBridge] ERROR dispatch_command: " .. errMsg .. "\n")
                        results[#results + 1] = {
                            commandId = cmd.commandId or "",
                            success = false,
                            message = "Erro Lua: " .. errMsg,
                            errorCode = "LUA_EXCEPTION"
                        }
                    end
                end
            end

            lastAck = {
                sequence = lastProcessedSequence,
                results = results
            }
            ticksSinceState = 999
        end
    end

    -- 2) Publish heartbeat periodically
    ticksSinceHeartbeat = ticksSinceHeartbeat + config.pollIntervalMs
    if ticksSinceHeartbeat >= config.heartbeatIntervalMs then
        ticksSinceHeartbeat = 0
        ipc.write_json(heartbeatPath, {
            schemaVersion = 1,
            modVersion = config.modVersion,
            ue4ssApiMode = apiMode,
            timestampUnixMs = ipc.unix_ms_now(),
            inGameplay = isSettled,
            lastProcessedSequence = lastProcessedSequence
        })
    end

    -- 3) Export mission catalog once per session & refresh missions list every ~2s while in gameplay
    ticksSinceMissions = ticksSinceMissions + config.pollIntervalMs
    if isSettled then
        pcall(missions.export_catalog_if_needed, missionsCatalogPath, ipc, false)
        if ticksSinceMissions >= 2000 then
            ticksSinceMissions = 0
            local okM, mList = pcall(missions.capture_missions)
            if okM and type(mList) == "table" then
                cachedMissions = mList
            end
        end
    else
        cachedMissions = {}
        missions.reset_catalog_flag()
    end

    -- 4) Publish backpack state + missions periodically
    ticksSinceState = ticksSinceState + config.pollIntervalMs
    if ticksSinceState >= config.statePublishIntervalMs then
        ticksSinceState = 0
        snapshotId = snapshotId + 1
        local ok, state = pcall(reader.capture_state, snapshotId, lastAck, ipc.iso_utc_now())
        if ok and state then
            state.missions = cachedMissions
            ipc.write_json(statePath, state)
        elseif not ok then
            print("[AstroInventoryBridge] ERROR capture_state: " .. tostring(state) .. "\n")
        end
    end
end

local function safe_tick()
    local ok, err = pcall(tick_on_game_thread)
    if not ok then
        print("[AstroInventoryBridge] ERROR tick: " .. tostring(err) .. "\n")
    end
end

if type(LoopInGameThreadWithDelay) == "function" then
    LoopInGameThreadWithDelay(config.pollIntervalMs, safe_tick)
else
    LoopAsync(config.pollIntervalMs, function()
        if type(ExecuteInGameThread) == "function" then
            ExecuteInGameThread(safe_tick)
        else
            safe_tick()
        end
        return false
    end)
end
