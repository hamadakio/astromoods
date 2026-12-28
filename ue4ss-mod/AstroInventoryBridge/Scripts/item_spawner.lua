-- Item spawner / slot mutator for UE4SS (must run on Game Thread)
-- Prefers SpawnItemTypeInSlot (works natively for all Astroneer resources, canisters, tools, augments).
local reader = require("backpack_reader")
local spawner = {}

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

local function clamp01(n)
    if type(n) ~= "number" or n ~= n then return 1.0 end
    if n < 0 then return 0.0 end
    if n > 1 then return 1.0 end
    return n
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

local function find_class_by_hint(hint)
    if type(hint) ~= "string" or #hint == 0 then return nil end
    local needle = hint:lower()
    local okAll, list = pcall(FindAllOf, "BlueprintGeneratedClass")
    if not okAll or not list then return nil end
    for _, raw in ipairs(list) do
        local cls = unwrap(raw)
        if cls then
            local okN, full = pcall(function() return cls:GetFullName() end)
            if okN and type(full) == "string" and full:lower():find(needle, 1, true) then
                return cls
            end
        end
    end
    return nil
end

local function get_cdo(uclass)
    local cls = unwrap(uclass)
    if not cls then return nil end

    local okMethod, methodCdo = pcall(function() return cls:GetClassDefaultObject() end)
    local mobj = okMethod and unwrap(methodCdo) or nil
    if mobj then return mobj end

    local okName, full = pcall(function() return cls:GetFullName() end)
    if okName and type(full) == "string" then
        local path = full:match("%s(.+)$") or full
        local pkg, clsName = path:match("^(.+)%.([^%.]+)$")
        if pkg and clsName then
            local okCdo, cdo = pcall(StaticFindObject, pkg .. ".Default__" .. clsName)
            local obj = okCdo and unwrap(cdo) or nil
            if obj then return obj end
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

    -- Handle soft class reference / string path fallback
    local okStr, pathStr = pcall(function() return rawPickup:ToString() end)
    if okStr and type(pathStr) == "string" and #pathStr > 0 and pathStr ~= "None" then
        return load_class(pathStr)
    end
    return nil
end

local function get_world(pawn)
    local p = unwrap(pawn)
    if p then
        local ok, w = pcall(function() return p:GetWorld() end)
        local obj = ok and unwrap(w) or nil
        if obj then return obj end
    end
    return nil
end

local function get_spawn_distances_for_tier(tier)
    local t = tonumber(tier) or 1
    if t >= 4 then return 640.0, 200.0 end
    if t == 3 then return 440.0, 150.0 end
    if t == 2 then return 280.0, 110.0 end
    return 180.0, 70.0
end

local function spawn_actor_near_player(pawn, actorClass, tier)
    local world = get_world(pawn)
    local cls = unwrap(actorClass)
    if not world or not cls then return nil end

    local fwdDist, upDist = get_spawn_distances_for_tier(tier)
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

    local ok, spawned = pcall(function()
        return world:SpawnActor(cls, loc, rot)
    end)
    return ok and unwrap(spawned) or nil
end

local function apply_item_fullness(actor, ratio)
    local a = unwrap(actor)
    if not a then return false end
    local clamped = clamp01(ratio)

    -- 1) Jetpack fuel canister child
    local fuelChild = reader.find_jetpack_fuel_canister(a)
    if fuelChild then
        local okFC, rawFC = pcall(function() return fuelChild.ItemComponent end)
        local fc = okFC and unwrap(rawFC) or nil
        if fc then
            local ok = pcall(function()
                fc:SetAmountUsingFullness(clamped, false)
            end)
            if ok then return true end
        end
    end

    -- 2) Battery PowerComponent
    local okCls, clsName = pcall(function() return a:GetClass():GetFullName() end)
    local lowCls = okCls and tostring(clsName):lower() or ""
    if lowCls:find("battery", 1, true) and not lowCls:find("rtg", 1, true) then
        local okPwr, pwrRaw = pcall(function() return a.PowerComponent or a.Power end)
        local pwr = okPwr and unwrap(pwrRaw) or nil
        if pwr then
            local ok = pcall(function()
                if type(pwr.Capacity) == "number" and pwr.Capacity > 0 then
                    pwr.CurrentCharge = pwr.Capacity * clamped
                end
            end)
            if ok then return true end
        end
    end

    -- 3) Standard ItemComponent fullness
    local okComp, rawComp = pcall(function() return a.ItemComponent end)
    local comp = okComp and unwrap(rawComp) or nil
    if not comp then return false end

    local okFull = pcall(function()
        comp:SetAmountUsingFullness(clamped, false)
    end)
    return okFull
end

local function is_slot_empty(slotsCdo, slotRef)
    local ok, item = pcall(function() return slotsCdo:GetSlotPrimaryItem(slotRef) end)
    return (not ok) or (unwrap(item) == nil)
end

local function try_spawn_into_slot(slotsCdo, slotRef, itemTypeClass, actorClass, pawn, requestedRatio)
    if not slotsCdo or slotRef == nil then return nil end

    local okValid, valid = pcall(function() return slotsCdo:SlotValid(slotRef) end)
    if not okValid or valid ~= true then return nil end

    if not is_slot_empty(slotsCdo, slotRef) then
        return nil
    end

    local placedActor = nil

    -- 1) Primary verified method: SpawnItemTypeInSlot (handles resources, gases, canisters, tools, augments)
    if itemTypeClass then
        local okTypeSpawn, okFlag = pcall(function()
            return slotsCdo:SpawnItemTypeInSlot(slotRef, itemTypeClass, true)
        end)
        if okTypeSpawn and okFlag == true then
            local okItem, item = pcall(function() return slotsCdo:GetSlotPrimaryItem(slotRef) end)
            placedActor = (okItem and unwrap(item)) or true
        end

        -- 2) Secondary: SpawnItemTypeInSlotWithDefaultContainer
        if not placedActor then
            local cdo = get_cdo(itemTypeClass)
            local defaultContainer = nil
            if cdo then
                pcall(function() defaultContainer = unwrap(cdo.DefaultContainerType) end)
            end
            if defaultContainer then
                local okCont, okFlag2 = pcall(function()
                    return slotsCdo:SpawnItemTypeInSlotWithDefaultContainer(slotRef, itemTypeClass, defaultContainer, true)
                end)
                if okCont and okFlag2 == true then
                    local okItem, item = pcall(function() return slotsCdo:GetSlotPrimaryItem(slotRef) end)
                    placedActor = (okItem and unwrap(item)) or true
                end
            end
        end
    end

    -- 3) Fallback: SpawnActorInSlot
    if not placedActor and actorClass then
        local okSpawn, spawned = pcall(function()
            return slotsCdo:SpawnActorInSlot(slotRef, actorClass)
        end)
        placedActor = okSpawn and unwrap(spawned) or nil
    end

    -- 4) Fallback: SpawnActor + EmplaceSlotItem
    if not placedActor and actorClass then
        local actor = spawn_actor_near_player(pawn, actorClass)
        if actor then
            local okEmp = pcall(function()
                slotsCdo:EmplaceSlotItem(slotRef, actor, true, true)
            end)
            if okEmp then
                placedActor = actor
            end
        end
    end

    if placedActor and type(requestedRatio) == "number" and requestedRatio < 0.999 then
        local targetObj = (placedActor ~= true) and placedActor or nil
        if targetObj then
            apply_item_fullness(targetObj, requestedRatio)
        end
    end

    return placedActor
end

local function grant_research_bytes(pawn, pc, delta)
    local amount = math.floor(tonumber(delta) or 0)
    if amount == 0 then return true end

    local rsCdo = reader.get_research_system_cdo()
    local world = get_world(pawn)

    -- 1) Primary verified API: UResearchSystem::AuthorityGrantResearchPoints(WorldContext, Points, SuppressToast)
    if rsCdo then
        if pawn then
            local ok1, res1 = pcall(function()
                return rsCdo:AuthorityGrantResearchPoints(pawn, amount, false)
            end)
            if ok1 and res1 ~= false then return true end
        end
        if world then
            local ok2, res2 = pcall(function()
                return rsCdo:AuthorityGrantResearchPoints(world, amount, false)
            end)
            if ok2 and res2 ~= false then return true end
        end
    end

    -- 2) Fallback: CheatManager on local PlayerController
    if pc then
        local okCM, rawCM = pcall(function() return pc.CheatManager end)
        local cm = okCM and unwrap(rawCM) or nil
        if cm then
            local ok3 = pcall(function() cm:AstroGrantResearchPoints(amount) end)
            if ok3 then return true end
            local ok4 = pcall(function() cm:ServerGrantResearchPoints(amount) end)
            if ok4 then return true end
        end
    end

    print(string.format("[AstroInventoryBridge] ERROR grant_research_bytes failed (delta=%d, rsCdo=%s, world=%s, pc=%s)\n",
        amount, tostring(rsCdo ~= nil), tostring(world ~= nil), tostring(pc ~= nil)))
    return false
end

local function remove_slot_item(backpack, deformTool, slotId)
    local slotsCdo = reader.get_slots_cdo()
    if not slotsCdo then
        return false, "Default__SlotsComponent indisponível", "API_UNAVAILABLE"
    end

    local _, slotRef = reader.resolve_slot_ref(backpack, deformTool, slotId)
    if slotRef == nil then
        return false, "Slot não resolvido: " .. tostring(slotId), "SLOT_NOT_FOUND"
    end

    local okItem, rawItem = pcall(function() return slotsCdo:GetSlotPrimaryItem(slotRef) end)
    local item = okItem and unwrap(rawItem) or nil
    if not item then
        return true, "Slot já estava vazio: " .. tostring(slotId), nil
    end

    pcall(function()
        slotsCdo:ReleaseItem(slotRef, item, false, false, 0.0, false)
    end)

    local okDestroy = pcall(function() item:K2_DestroyActor() end)
    if okDestroy then
        return true, "Item removido de " .. tostring(slotId), nil
    end
    return false, "Falha ao destruir ator do slot " .. tostring(slotId), "DESTROY_FAILED"
end

function spawner.execute_command(cmd)
    local cmdId = cmd.commandId or ""
    local action = cmd.action or ""
    local payload = cmd.payload or {}

    if action == "RefreshState" then
        return { commandId = cmdId, success = true, message = "Estado atualizado." }
    end

    local isSettled, pawn, backpack = reader.is_gameplay_settled()
    if not isSettled or not pawn or not backpack then
        return {
            commandId = cmdId,
            success = false,
            message = "Aguardando carregamento completo do mundo/mochila no Astroneer.",
            errorCode = "NOT_IN_GAMEPLAY"
        }
    end

    local deformTool = reader.get_deform_tool(backpack)
    local slotsCdo = reader.get_slots_cdo()

    if action == "SpawnItem" then
        local itemTypeClass = load_class(payload.itemTypePath)
        local actorClass = load_class(payload.blueprintPath)

        -- Dynamic fallback if path differs in a newer Astroneer patch
        if not itemTypeClass and payload.itemId then
            local hint = payload.itemId:gsub("_", "")
            itemTypeClass = find_class_by_hint(hint .. "_it_c") or find_class_by_hint("itemtypes/" .. hint)
        end
        if not actorClass and itemTypeClass then
            actorClass = resolve_pickup_actor(itemTypeClass)
        end
        if not actorClass and not itemTypeClass and payload.itemId then
            actorClass = find_class_by_hint(payload.itemId:gsub("_", "") .. "_bp_c")
                or find_class_by_hint(payload.itemId:gsub("_", ""))
        end

        local tier = tonumber(payload.tier) or 1

        if not itemTypeClass and not actorClass then
            print(string.format("[AstroInventoryBridge] CLASS_NOT_FOUND id=%s itemType=%s bp=%s\n",
                tostring(payload.itemId), tostring(payload.itemTypePath), tostring(payload.blueprintPath)))
            return {
                commandId = cmdId,
                success = false,
                message = "Classe não encontrada: " .. tostring(payload.itemTypePath or payload.blueprintPath),
                errorCode = "CLASS_NOT_FOUND"
            }
        end

        local requestedRatio = nil
        if tier <= 1 and type(payload.amount) == "number" and payload.amount >= 0 and payload.amount < 100 then
            requestedRatio = payload.amount / 100.0
        end

        local target = (tier >= 2) and "NearPlayer" or (payload.target or "FirstFreeSlot")
        if target == "BackpackSlot" and payload.slotId then
            local _, sref = reader.resolve_slot_ref(backpack, deformTool, payload.slotId)
            local placed = sref and try_spawn_into_slot(slotsCdo, sref, itemTypeClass, actorClass, pawn, requestedRatio) or nil
            if placed then
                return { commandId = cmdId, success = true, message = "Item spawnado em " .. tostring(payload.slotId) }
            end
        elseif target == "FirstFreeSlot" then
            for i = 0, 7 do
                local sid = "main_" .. tostring(i)
                local _, sref = reader.resolve_slot_ref(backpack, deformTool, sid)
                local placed = sref and try_spawn_into_slot(slotsCdo, sref, itemTypeClass, actorClass, pawn, requestedRatio) or nil
                if placed then
                    return { commandId = cmdId, success = true, message = "Item spawnado em " .. sid }
                end
            end
        end

        if payload.fallbackSpawnNearPlayer ~= false or tier >= 2 then
            if not actorClass then
                print(string.format("[AstroInventoryBridge] PICKUP_ACTOR_MISSING id=%s tier=%d itemType=%s\n",
                    tostring(payload.itemId), tier, tostring(payload.itemTypePath)))
                return {
                    commandId = cmdId,
                    success = false,
                    message = "PickupActor não encontrado para spawnar no mundo: " .. tostring(payload.displayName or payload.itemId),
                    errorCode = "PICKUP_ACTOR_MISSING"
                }
            end

            local actor = spawn_actor_near_player(pawn, actorClass, tier)
            if actor then
                -- Only apply ItemType fullness on Tier 1 resources/canisters; never mutate Tier 2-4 machines/vehicles
                if tier <= 1 then
                    local ratio = (requestedRatio ~= nil) and requestedRatio or 1.0
                    if itemTypeClass then
                        local okComp, rawComp = pcall(function() return actor.ItemComponent end)
                        local comp = okComp and unwrap(rawComp) or nil
                        if comp and comp.SetItemUsingFullness then
                            pcall(function()
                                comp:SetItemUsingFullness(itemTypeClass, clamp01(ratio), false)
                            end)
                        elseif requestedRatio ~= nil then
                            apply_item_fullness(actor, requestedRatio)
                        end
                    elseif requestedRatio ~= nil then
                        apply_item_fullness(actor, requestedRatio)
                    end
                end
                local tierSuffix = tier >= 2 and string.format(" (T%d)", tier) or ""
                return {
                    commandId = cmdId,
                    success = true,
                    message = "Spawnado próximo ao jogador: " .. tostring(payload.displayName or payload.itemId) .. tierSuffix
                }
            end
        end

        return {
            commandId = cmdId,
            success = false,
            message = "Falha ao spawnar item: " .. tostring(payload.displayName or payload.itemId),
            errorCode = "SPAWN_FAILED"
        }

    elseif action == "RemoveSlotItem" then
        local ok, msg, err = remove_slot_item(backpack, deformTool, payload.slotId)
        return { commandId = cmdId, success = ok, message = msg, errorCode = err }

    elseif action == "ClearBackpack" then
        local count = 0
        for i = 0, 7 do
            local ok = remove_slot_item(backpack, deformTool, "main_" .. tostring(i))
            if ok then count = count + 1 end
        end
        if payload.includeAux then
            remove_slot_item(backpack, deformTool, "aux_left")
            remove_slot_item(backpack, deformTool, "aux_right")
            count = count + 2
        end
        if payload.includeTerrainTool then
            for i = 0, 2 do
                remove_slot_item(backpack, deformTool, "tool_" .. tostring(i))
                count = count + 1
            end
        end
        return { commandId = cmdId, success = true, message = "Limpeza executada (" .. tostring(count) .. " slots)." }

    elseif action == "SetItemAmount" then
        local _, sref = reader.resolve_slot_ref(backpack, deformTool, payload.slotId)
        if slotsCdo and sref then
            local okItem, rawItem = pcall(function() return slotsCdo:GetSlotPrimaryItem(sref) end)
            local item = okItem and unwrap(rawItem) or nil
            if item then
                local ratio = nil
                if type(payload.fillRatio) == "number" then
                    ratio = clamp01(payload.fillRatio)
                elseif type(payload.amount) == "number" then
                    ratio = clamp01(payload.amount / 100.0)
                end

                if ratio ~= nil and apply_item_fullness(item, ratio) then
                    return {
                        commandId = cmdId,
                        success = true,
                        message = string.format("Carga de %s ajustada para %d%%.", tostring(payload.slotId), math.floor(ratio * 100 + 0.5))
                    }
                end
            end
        end
        return { commandId = cmdId, success = false, message = "Não foi possível ajustar carga.", errorCode = "SET_AMOUNT_FAILED" }

    elseif action == "ApplyKit" then
        local applied = 0
        if payload.clearBeforeApply then
            for i = 0, 7 do
                remove_slot_item(backpack, deformTool, "main_" .. tostring(i))
            end
            remove_slot_item(backpack, deformTool, "aux_left")
            remove_slot_item(backpack, deformTool, "aux_right")
        end
        if type(payload.entries) == "table" then
            for _, entry in ipairs(payload.entries) do
                local subRes = spawner.execute_command({
                    commandId = cmdId,
                    action = "SpawnItem",
                    payload = {
                        itemId = entry.itemId,
                        blueprintPath = entry.blueprintPath,
                        itemTypePath = entry.itemTypePath,
                        target = "BackpackSlot",
                        slotId = entry.slotId,
                        amount = entry.amount
                    }
                })
                if subRes.success then applied = applied + 1 end
            end
        end
        return { commandId = cmdId, success = true, message = "Kit aplicado (" .. tostring(applied) .. " itens)." }

    elseif action == "UtilityAction" then
        local ut = payload.utilityType
        if ut == "RefillOxygen" then
            local ok = pcall(function() pawn.OxygenLevel = 1.0 end)
            return { commandId = cmdId, success = ok, message = ok and "Oxigênio recarregado!" or "Falha ao recarregar oxigênio." }
        elseif ut == "RefillPower" then
            local ok = pcall(function()
                local pwr = unwrap(backpack.PowerComponent or backpack.Power)
                if pwr then
                    pwr.CurrentCharge = pwr.Capacity
                end
            end)
            return { commandId = cmdId, success = ok, message = ok and "Energia recarregada!" or "Falha ao recarregar energia." }
        elseif ut == "AddBytes" and type(payload.numericValue) == "number" then
            local pc = reader.get_local_controller()
            local delta = math.floor(payload.numericValue)
            local ok = grant_research_bytes(pawn, pc, delta)
            return {
                commandId = cmdId,
                success = ok,
                message = ok and string.format("%+d Bytes adicionados!", delta) or "Falha ao adicionar Bytes via ResearchSystem.",
                errorCode = ok and nil or "BYTES_GRANT_FAILED"
            }
        elseif ut == "SetBytes" and type(payload.numericValue) == "number" then
            local pc = reader.get_local_controller()
            local target = math.max(0, math.floor(payload.numericValue))
            local current = reader.get_research_bytes(pc)
            local delta = target - current
            if delta == 0 then
                return { commandId = cmdId, success = true, message = string.format("Bytes já estão em %d.", target) }
            end
            local ok = grant_research_bytes(pawn, pc, delta)
            return {
                commandId = cmdId,
                success = ok,
                message = ok and string.format("Bytes ajustados para %d (%+d).", target, delta) or "Falha ao ajustar Bytes via ResearchSystem.",
                errorCode = ok and nil or "BYTES_SET_FAILED"
            }
        end
    end

    return {
        commandId = cmdId,
        success = false,
        message = "Ação desconhecida: " .. tostring(action),
        errorCode = "UNKNOWN_ACTION"
    }
end

return spawner
