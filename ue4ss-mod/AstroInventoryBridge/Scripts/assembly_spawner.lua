-- Recursive multi-layer Astroneer assembly spawner (Depth 0 -> 1 -> 2 -> 3)
-- Schedules child waves with ExecuteWithDelay so Unreal completes BeginPlay on parent SlotsComponents.
local reader = require("backpack_reader")
local spawner = {}

local MAX_TOTAL_SPAWNS = 64
local WAVE_DELAY_MS = 180

local function unwrap(v)
    if v == nil then return nil end
    local okGet, inner = pcall(function()
        if type(v) == "userdata" and type(v.get) == "function" then
            return v:get()
        end
        return v
    end)
    local obj = okGet and inner or v
    if obj == nil then return nil end
    local okValid, valid = pcall(function() return obj:IsValid() end)
    if okValid and valid == true then
        return obj
    end
    return nil
end

local function extract_fstring(val)
    if val == nil then return nil end
    if type(val) == "string" then
        return (#val > 0 and val ~= "None") and val or nil
    end
    local ok, str = pcall(function() return val:ToString() end)
    if ok and type(str) == "string" and #str > 0 and str ~= "None" then
        return str
    end
    return nil
end

local function load_class(classPath)
    if type(classPath) ~= "string" or #classPath == 0 then return nil end
    local okFind, cls = pcall(StaticFindObject, classPath)
    local obj = okFind and unwrap(cls) or nil
    if obj then return obj end
    if type(LoadAsset) == "function" then
        local okLoad, loaded = pcall(LoadAsset, classPath)
        local lobj = okLoad and unwrap(loaded) or nil
        if lobj then return lobj end
    end
    return nil
end

local function get_cdo(uclass)
    local cls = unwrap(uclass)
    if not cls then return nil end
    local okM, mcdo = pcall(function() return cls:GetClassDefaultObject() end)
    local mobj = okM and unwrap(mcdo) or nil
    if mobj then return mobj end
    local okN, full = pcall(function() return cls:GetFullName() end)
    if okN and type(full) == "string" then
        local path = full:match("%s(.+)$") or full
        local pkg, clsName = path:match("^(.+)%.([^%.]+)$")
        if pkg and clsName then
            local okC, cdo = pcall(StaticFindObject, pkg .. ".Default__" .. clsName)
            return okC and unwrap(cdo) or nil
        end
    end
    return nil
end

local function resolve_pickup_actor(itemTypeClass)
    local cdo = get_cdo(itemTypeClass)
    if not cdo then return nil end
    local okP, rawPickup = pcall(function() return cdo.PickupActor end)
    if not okP or rawPickup == nil then return nil end
    local direct = unwrap(rawPickup)
    if direct then return direct end
    local pathStr = extract_fstring(rawPickup)
    if pathStr then return load_class(pathStr) end
    return nil
end

local function is_non_storage_slot(nameLower)
    for _, kw in ipairs({ "power", "oxygen", "cable", "hose", "indicator", "control", "plug", "input", "output", "printer" }) do
        if nameLower:find(kw, 1, true) then
            return true
        end
    end
    return false
end

local function collect_storage_slots(parentActor)
    local sc = reader.get_slots_component(parentActor)
    local slotsCdo = reader.get_slots_cdo()
    local result = {}
    if not sc or not slotsCdo then return result, nil, nil end

    pcall(function()
        local arr = sc.Slots
        if arr and type(arr.ForEach) == "function" then
            arr:ForEach(function(_, elem)
                pcall(function()
                    local fs = (type(elem) == "userdata" and type(elem.get) == "function") and elem:get() or elem
                    if not fs then return end
                    local name = extract_fstring(fs.Name)
                    if not name or is_non_storage_slot(name:lower()) then return end
                    local tier = tonumber(fs.SlotTier) or 1
                    local okRef, sref = pcall(function() return sc:MakeReference(FName(name)) end)
                    if okRef and sref ~= nil then
                        local okV, valid = pcall(function() return slotsCdo:SlotValid(sref) end)
                        if okV and valid == true then
                            result[#result + 1] = { name = name, tier = tier, ref = sref }
                        end
                    end
                end)
            end)
        end
    end)

    return result, sc, slotsCdo
end

local function is_slot_empty(slotsCdo, slotRef)
    local ok, prim = pcall(function() return slotsCdo:GetSlotPrimaryItem(slotRef) end)
    return (not ok) or (unwrap(prim) == nil)
end

local function spawn_into_slot(slotsCdo, slotRef, world, itemTypePath, blueprintPath, fallbackLoc, fallbackRot)
    local itemTypeClass = load_class(itemTypePath)
    local actorClass = load_class(blueprintPath)
    if not actorClass and itemTypeClass then
        actorClass = resolve_pickup_actor(itemTypeClass)
    end

    -- 1) Native SpawnItemTypeInSlot
    if itemTypeClass then
        local ok, placed = pcall(function() return slotsCdo:SpawnItemTypeInSlot(slotRef, itemTypeClass, true) end)
        if ok and placed == true then
            local okI, item = pcall(function() return slotsCdo:GetSlotPrimaryItem(slotRef) end)
            return okI and unwrap(item) or nil
        end
    end

    -- 2) Native SpawnActorInSlot
    if actorClass then
        local ok, actor = pcall(function() return slotsCdo:SpawnActorInSlot(slotRef, actorClass) end)
        local obj = ok and unwrap(actor) or nil
        if obj then return obj end
    end

    -- 3) Fallback: SpawnActor + EmplaceSlotItem with weld=true (survives save/reload)
    if actorClass and world then
        local okS, raw = pcall(function() return world:SpawnActor(actorClass, fallbackLoc, fallbackRot) end)
        local obj = okS and unwrap(raw) or nil
        if obj then
            pcall(function() slotsCdo:EmplaceSlotItem(slotRef, obj, true, true) end)
            return obj
        end
    end

    return nil
end

local function run_on_game_thread(fn)
    if type(ExecuteWithDelay) == "function" then
        ExecuteWithDelay(WAVE_DELAY_MS, function()
            if type(ExecuteInGameThread) == "function" then
                ExecuteInGameThread(function() pcall(fn) end)
            else
                pcall(fn)
            end
        end)
    else
        pcall(fn)
    end
end

local function get_distances(tier)
    local t = tonumber(tier) or 3
    if t >= 4 then return 640.0, 180.0 end
    if t == 3 then return 460.0, 150.0 end
    if t == 2 then return 300.0, 110.0 end
    return 200.0, 70.0
end

local function schedule_child_wave(tasks, world, fallbackLoc, fallbackRot, state)
    if not tasks or #tasks == 0 or state.spawned >= MAX_TOTAL_SPAWNS then
        print(string.format("[AstroInventoryBridge] Assembly concluida | total spawned=%d\n", state.spawned))
        return
    end

    run_on_game_thread(function()
        local nextWave = {}

        for _, task in ipairs(tasks) do
            if state.spawned >= MAX_TOTAL_SPAWNS then break end
            local parent = unwrap(task.parent)
            local node = task.node
            if parent and node then
                local slots, _, slotsCdo = collect_storage_slots(parent)
                if slotsCdo and #slots > 0 then
                    -- A) Fill every free Tier-1 slot on this container with fillAllSubslotsWithItemTypePath
                    if type(node.fillAllSubslotsWithItemTypePath) == "string" and #node.fillAllSubslotsWithItemTypePath > 0 then
                        for _, s in ipairs(slots) do
                            if state.spawned >= MAX_TOTAL_SPAWNS then break end
                            if is_slot_empty(slotsCdo, s.ref) then
                                local spawnedChild = spawn_into_slot(
                                    slotsCdo, s.ref, world,
                                    node.fillAllSubslotsWithItemTypePath,
                                    node.fillAllSubslotsWithBlueprintPath,
                                    fallbackLoc, fallbackRot
                                )
                                if spawnedChild then
                                    state.spawned = state.spawned + 1
                                end
                            end
                        end
                    end

                    -- B) Explicit child modules attached to matching tier slots
                    if type(node.children) == "table" and #node.children > 0 then
                        for _, childNode in ipairs(node.children) do
                            if state.spawned >= MAX_TOTAL_SPAWNS then break end
                            local childTier = tonumber(childNode.tier) or 1
                            local chosenSlot = nil

                            if type(childNode.slotName) == "string" and #childNode.slotName > 0 then
                                for _, s in ipairs(slots) do
                                    if s.name == childNode.slotName and is_slot_empty(slotsCdo, s.ref) then
                                        chosenSlot = s
                                        break
                                    end
                                end
                            end

                            if not chosenSlot then
                                for _, s in ipairs(slots) do
                                    if s.tier >= childTier and is_slot_empty(slotsCdo, s.ref) then
                                        chosenSlot = s
                                        break
                                    end
                                end
                            end

                            if not chosenSlot then
                                for _, s in ipairs(slots) do
                                    if is_slot_empty(slotsCdo, s.ref) then
                                        chosenSlot = s
                                        break
                                    end
                                end
                            end

                            if chosenSlot then
                                local spawnedChild = spawn_into_slot(
                                    slotsCdo, chosenSlot.ref, world,
                                    childNode.itemTypePath,
                                    childNode.blueprintPath,
                                    fallbackLoc, fallbackRot
                                )
                                if spawnedChild then
                                    state.spawned = state.spawned + 1
                                    if (type(childNode.children) == "table" and #childNode.children > 0) or
                                       (type(childNode.fillAllSubslotsWithItemTypePath) == "string" and #childNode.fillAllSubslotsWithItemTypePath > 0) then
                                        nextWave[#nextWave + 1] = { parent = spawnedChild, node = childNode }
                                    end
                                end
                            end
                        end
                    end
                end
            end
        end

        if #nextWave > 0 then
            schedule_child_wave(nextWave, world, fallbackLoc, fallbackRot, state)
        else
            print(string.format("[AstroInventoryBridge] Assembly concluida | total spawned=%d\n", state.spawned))
        end
    end)
end

function spawner.spawn_assembly(cmd, pawn)
    local cmdId = cmd.commandId or ""
    local payload = cmd.payload or {}
    local root = payload.root

    if not pawn or not root then
        return {
            commandId = cmdId,
            success = false,
            message = "Payload de montagem inválido ou jogador fora do jogo.",
            errorCode = "INVALID_ASSEMBLY"
        }
    end

    local okW, rawWorld = pcall(function() return pawn:GetWorld() end)
    local world = okW and unwrap(rawWorld) or nil
    if not world then
        return { commandId = cmdId, success = false, message = "UWorld indisponível.", errorCode = "NO_WORLD" }
    end

    local itemTypeClass = load_class(root.itemTypePath)
    local actorClass = load_class(root.blueprintPath)
    if not actorClass and itemTypeClass then
        actorClass = resolve_pickup_actor(itemTypeClass)
    end
    if not actorClass then
        return {
            commandId = cmdId,
            success = false,
            message = "Classe raiz não encontrada: " .. tostring(root.itemTypePath or root.blueprintPath),
            errorCode = "ROOT_CLASS_NOT_FOUND"
        }
    end

    local fwdDist, upDist = get_distances(root.tier)
    local loc = { X = 0, Y = 0, Z = 0 }
    local rot = { Pitch = 0, Yaw = 0, Roll = 0 }
    pcall(function()
        local pLoc = pawn:K2_GetActorLocation()
        local fwd = pawn:GetActorForwardVector()
        local upVec = pawn:GetActorUpVector()
        local pRot = pawn:K2_GetActorRotation()
        local ux = (upVec and type(upVec.X) == "number") and upVec.X or 0.0
        local uy = (upVec and type(upVec.Y) == "number") and upVec.Y or 0.0
        local uz = (upVec and type(upVec.Z) == "number") and upVec.Z or 1.0
        loc.X = pLoc.X + fwd.X * fwdDist + ux * upDist
        loc.Y = pLoc.Y + fwd.Y * fwdDist + uy * upDist
        loc.Z = pLoc.Z + fwd.Z * fwdDist + uz * upDist
        if pRot then
            rot.Pitch = pRot.Pitch or 0.0
            rot.Yaw = pRot.Yaw or 0.0
            rot.Roll = pRot.Roll or 0.0
        end
    end)

    local okSpawn, rawRoot = pcall(function() return world:SpawnActor(actorClass, loc, rot) end)
    local rootActor = okSpawn and unwrap(rawRoot) or nil
    if not rootActor then
        return {
            commandId = cmdId,
            success = false,
            message = "Falha ao spawnar base da montagem: " .. tostring(payload.name or root.itemId),
            errorCode = "ROOT_SPAWN_FAILED"
        }
    end

    local state = { spawned = 1 }
    if (type(root.children) == "table" and #root.children > 0) or
       (type(root.fillAllSubslotsWithItemTypePath) == "string" and #root.fillAllSubslotsWithItemTypePath > 0) then
        schedule_child_wave({ { parent = rootActor, node = root } }, world, loc, rot, state)
    end

    return {
        commandId = cmdId,
        success = true,
        message = string.format("Montagem '%s' iniciada! Aguarde ~1s enquanto os módulos acoplam.", tostring(payload.name or root.itemId))
    }
end

return spawner
