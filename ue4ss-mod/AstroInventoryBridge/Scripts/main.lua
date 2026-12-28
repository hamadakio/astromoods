-- AstroInventoryBridge UE4SS Mod Entry Point
local config = require("config")
local ipc = require("ipc")
local reader = require("backpack_reader")
local spawner = require("item_spawner")

local commandsPath = config.ipcDirectory .. "\\commands.json"
local statePath = config.ipcDirectory .. "\\state.json"
local heartbeatPath = config.ipcDirectory .. "\\heartbeat.json"

ipc.ensure_dir(config.ipcDirectory)

local lastProcessedSequence = 0
local lastProcessedCommandId = nil
local snapshotId = 0
local lastAck = nil
local ticksSinceHeartbeat = 999
local ticksSinceState = 999
local apiMode = (type(LoopInGameThreadWithDelay) == "function")
    and "LoopInGameThreadWithDelay"
    or "LoopAsync+ExecuteInGameThread"

-- Startup guard: ignore any stale commands.json left on disk before Astroneer launched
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

local function tick_on_game_thread()
    -- Check gameplay settle state before polling/executing commands
    local isSettled = reader.is_gameplay_settled()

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
                    local ok, res = pcall(spawner.execute_command, cmd)
                    if ok and res then
                        results[#results + 1] = res
                    else
                        local errMsg = tostring(res)
                        print("[AstroInventoryBridge] ERROR execute_command: " .. errMsg .. "\n")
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
            ticksSinceState = 999 -- publish state immediately after command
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

    -- 3) Publish backpack state periodically
    ticksSinceState = ticksSinceState + config.pollIntervalMs
    if ticksSinceState >= config.statePublishIntervalMs then
        ticksSinceState = 0
        snapshotId = snapshotId + 1
        local ok, state = pcall(reader.capture_state, snapshotId, lastAck, ipc.iso_utc_now())
        if ok and state then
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
