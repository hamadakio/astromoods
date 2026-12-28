-- Co-op-safe Astroneer Backpack / DeformTool reader for UE4SS (UE 4.27.2)
-- Uses exact Astroneer slot names verified from UE4SS.log:
--   Backpack: "Aux Slot Left", "Aux Slot Right", "Item Slot 1".."Item Slot 8"
--   DeformTool: "AugmentSlot1".."AugmentSlot3"
local reader = {}

local SETTLE_TICKS_REQUIRED = 10
local settleTicks = 0
local loggedSlotMapForBackpack = nil
local cachedBackpackMap = nil
local cachedToolMap = nil

local EXACT_BACKPACK_SLOTS = {
    aux_left  = "Aux Slot Left",
    aux_right = "Aux Slot Right",
    main_0    = "Item Slot 1",
    main_1    = "Item Slot 2",
    main_2    = "Item Slot 3",
    main_3    = "Item Slot 4",
    main_4    = "Item Slot 5",
    main_5    = "Item Slot 6",
    main_6    = "Item Slot 7",
    main_7    = "Item Slot 8"
}

local EXACT_TOOL_SLOTS = {
    tool_0 = "AugmentSlot1",
    tool_1 = "AugmentSlot2",
    tool_2 = "AugmentSlot3"
}

local CANONICAL_SLOTS = {
    { slotId = "main_0", group = "Main", index = 0 },
    { slotId = "main_1", group = "Main", index = 1 },
    { slotId = "main_2", group = "Main", index = 2 },
    { slotId = "main_3", group = "Main", index = 3 },
    { slotId = "main_4", group = "Main", index = 4 },
    { slotId = "main_5", group = "Main", index = 5 },
    { slotId = "main_6", group = "Main", index = 6 },
    { slotId = "main_7", group = "Main", index = 7 },
    { slotId = "aux_left", group = "Aux", index = 0 },
    { slotId = "aux_right", group = "Aux", index = 1 },
    { slotId = "tool_0", group = "TerrainTool", index = 0 },
    { slotId = "tool_1", group = "TerrainTool", index = 1 },
    { slotId = "tool_2", group = "TerrainTool", index = 2 }
}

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

local function is_valid(obj)
    return unwrap(obj) ~= nil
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

local function clamp01(n)
    if type(n) ~= "number" or n ~= n then return 0.0 end
    if n < 0 then return 0.0 end
    if n > 1 then return 1.0 end
    return n
end

function reader.get_slots_cdo()
    local ok, cdo = pcall(StaticFindObject, "/Script/Astro.Default__SlotsComponent")
    if ok then
        local obj = unwrap(cdo)
        if obj then return obj end
    end
    return nil
end

function reader.get_research_system_cdo()
    local ok, cdo = pcall(StaticFindObject, "/Script/Astro.Default__ResearchSystem")
    if ok then
        local obj = unwrap(cdo)
        if obj then return obj end
    end
    return nil
end

function reader.get_research_bytes(localController)
    local pc = unwrap(localController) or reader.get_local_controller()
    local rsCdo = reader.get_research_system_cdo()

    -- 1) Primary verified API: UResearchSystem::GetCurrentResearchPointBalance(PlayerController)
    if rsCdo and pc then
        local ok, bal = pcall(function()
            return rsCdo:GetCurrentResearchPointBalance(pc)
        end)
        if ok and type(bal) == "number" then
            return math.max(0, math.floor(bal + 0.5))
        end
    end

    -- 2) Fallback: AAstroGameState.CurrentResearchPointBalance
    local gsVal = nil
    pcall(function()
        local gs = unwrap(FindFirstOf("AstroGameState"))
        if gs and type(gs.CurrentResearchPointBalance) == "number" then
            gsVal = math.max(0, math.floor(gs.CurrentResearchPointBalance + 0.5))
        end
    end)
    if gsVal ~= nil then return gsVal end

    -- 3) Fallback: AAstroPlayerState.CurrentResearchPointBalance
    local psVal = nil
    if pc then
        pcall(function()
            local ps = unwrap(pc.PlayerState)
            if ps and type(ps.CurrentResearchPointBalance) == "number" then
                psVal = math.max(0, math.floor(ps.CurrentResearchPointBalance + 0.5))
            end
        end)
    end
    return psVal or 0
end

function reader.get_local_controller()
    local ok, controllers = pcall(FindAllOf, "AstroPlayerController")
    if ok and controllers then
        for _, raw in ipairs(controllers) do
            local pc = unwrap(raw)
            if pc then
                local lok, isLocal = pcall(function() return pc:IsLocalController() end)
                if lok and isLocal == true then
                    return pc
                end
            end
        end
    end
    local fok, fallback = pcall(FindFirstOf, "AstroPlayerController")
    if fok then return unwrap(fallback) end
    return nil
end

function reader.get_player_pawn()
    local pc = reader.get_local_controller()
    if pc then
        local ok, pawn = pcall(function() return pc:K2_GetPawn() end)
        local obj = ok and unwrap(pawn) or nil
        if obj then return obj end
    end
    for _, clsName in ipairs({ "DesignAstro_C", "AstroCharacter" }) do
        local ok, pawn = pcall(FindFirstOf, clsName)
        local obj = ok and unwrap(pawn) or nil
        if obj then return obj end
    end
    return nil
end

function reader.get_backpack(pawn)
    local p = unwrap(pawn)
    if p then
        local ok1, bp1 = pcall(function() return p.Backpack end)
        local obj1 = ok1 and unwrap(bp1) or nil
        if obj1 then return obj1 end

        local ok2, bp2 = pcall(function() return p:GetBackpack() end)
        local obj2 = ok2 and unwrap(bp2) or nil
        if obj2 then return obj2 end
    end
    local fok, bpFallback = pcall(FindFirstOf, "BackpackRail_C")
    if fok then return unwrap(bpFallback) end
    return nil
end

function reader.get_deform_tool(backpack)
    local bp = unwrap(backpack)
    if bp then
        local ok, tool = pcall(function() return bp.CachedDeformTool end)
        local obj = ok and unwrap(tool) or nil
        if obj then return obj end
    end
    local fok, fallback = pcall(FindFirstOf, "DeformTool")
    if fok then return unwrap(fallback) end
    return nil
end

function reader.get_slots_component(actor)
    local a = unwrap(actor)
    if not a then return nil end
    for _, prop in ipairs({ "SlotsComponent", "Slots" }) do
        local ok, comp = pcall(function() return a[prop] end)
        local obj = ok and unwrap(comp) or nil
        if obj then return obj end
    end
    return nil
end

function reader.is_gameplay_settled()
    local pawn = reader.get_player_pawn()
    local backpack = pawn and reader.get_backpack(pawn) or nil
    if pawn and backpack then
        if settleTicks < SETTLE_TICKS_REQUIRED then
            settleTicks = settleTicks + 1
        end
        return settleTicks >= SETTLE_TICKS_REQUIRED, pawn, backpack
    end

    settleTicks = 0
    loggedSlotMapForBackpack = nil
    cachedBackpackMap = nil
    cachedToolMap = nil
    return false, nil, nil
end

local function discover_slot_names(slotsComp)
    local names = {}
    if not is_valid(slotsComp) then return names end

    local okArr, arr = pcall(function() return slotsComp.Slots end)
    if not okArr or arr == nil then return names end

    local okIter = pcall(function()
        arr:ForEach(function(_, elem)
            if elem == nil then return end
            local slotName = nil
            local okElem = pcall(function()
                local slotStruct = (type(elem) == "userdata" and type(elem.get) == "function") and elem:get() or elem
                if slotStruct and slotStruct.Name ~= nil then
                    slotName = extract_fstring(slotStruct.Name)
                end
            end)
            if okElem and slotName then
                names[#names + 1] = slotName
            end
        end)
    end)

    if not okIter and type(arr) == "table" then
        for _, elem in ipairs(arr) do
            local okElem, slotName = pcall(function() return extract_fstring(elem.Name) end)
            if okElem and slotName then
                names[#names + 1] = slotName
            end
        end
    end

    return names
end

local function make_valid_slot_ref(slotsComp, slotName)
    local sc = unwrap(slotsComp)
    local slotsCdo = reader.get_slots_cdo()
    if not sc or not slotsCdo or type(slotName) ~= "string" or #slotName == 0 then
        return nil
    end

    local okRef, slotRef = pcall(function() return sc:MakeReference(FName(slotName)) end)
    if not okRef or slotRef == nil then
        return nil
    end

    local okValid, isValidRef = pcall(function() return slotsCdo:SlotValid(slotRef) end)
    if okValid and isValidRef == true then
        return slotRef
    end
    return nil
end

local function ensure_slot_maps(backpack, deformTool)
    local bpAddr = nil
    pcall(function() bpAddr = backpack:GetAddress() end)
    if bpAddr ~= nil and loggedSlotMapForBackpack == bpAddr and cachedBackpackMap ~= nil then
        return cachedBackpackMap, cachedToolMap or {}
    end

    local bpSlotsComp = reader.get_slots_component(backpack)
    local toolSlotsComp = reader.get_slots_component(deformTool)
    local bpNames = discover_slot_names(bpSlotsComp)
    local toolNames = discover_slot_names(toolSlotsComp)

    local bpNameSet = {}
    for _, n in ipairs(bpNames) do bpNameSet[n] = true end
    local toolNameSet = {}
    for _, n in ipairs(toolNames) do toolNameSet[n] = true end

    local bpMap = {}
    for slotId, exactName in pairs(EXACT_BACKPACK_SLOTS) do
        if bpNameSet[exactName] then
            bpMap[slotId] = exactName
        end
    end

    local toolMap = {}
    for slotId, exactName in pairs(EXACT_TOOL_SLOTS) do
        if toolNameSet[exactName] then
            toolMap[slotId] = exactName
        end
    end

    -- Fallback only if exact names weren't found
    if not bpMap["main_0"] then
        local idx = 0
        for _, n in ipairs(bpNames) do
            local low = n:lower()
            if low:find("item slot", 1, true) and idx < 8 then
                bpMap["main_" .. tostring(idx)] = n
                idx = idx + 1
            end
        end
    end
    if not toolMap["tool_0"] then
        local idx = 0
        for _, n in ipairs(toolNames) do
            local low = n:lower()
            if low:find("augment", 1, true) and idx < 3 then
                toolMap["tool_" .. tostring(idx)] = n
                idx = idx + 1
            end
        end
    end

    if bpAddr ~= nil and loggedSlotMapForBackpack ~= bpAddr then
        loggedSlotMapForBackpack = bpAddr
        cachedBackpackMap = bpMap
        cachedToolMap = toolMap

        local bpMappedParts = {}
        for k, v in pairs(bpMap) do bpMappedParts[#bpMappedParts + 1] = k .. "=" .. v end
        local toolMappedParts = {}
        for k, v in pairs(toolMap) do toolMappedParts[#toolMappedParts + 1] = k .. "=" .. v end

        print(string.format("[AstroInventoryBridge] Mapped exact slots | Backpack=[%s] | Tool=[%s]\n",
            table.concat(bpMappedParts, ", "), table.concat(toolMappedParts, ", ")))
    end

    return bpMap, toolMap
end

function reader.resolve_slot_ref(backpack, deformTool, slotId)
    local bp = unwrap(backpack)
    if not bp or type(slotId) ~= "string" then
        return nil, nil, nil
    end

    local bpMap, toolMap = ensure_slot_maps(bp, deformTool)
    if slotId:sub(1, 5) == "tool_" then
        local slotName = toolMap[slotId]
        local sc = reader.get_slots_component(deformTool)
        local ref = slotName and make_valid_slot_ref(sc, slotName) or nil
        return sc, ref, slotName
    else
        local slotName = bpMap[slotId]
        local sc = reader.get_slots_component(bp)
        local ref = slotName and make_valid_slot_ref(sc, slotName) or nil
        return sc, ref, slotName
    end
end

local function extract_class_path(actor)
    local a = unwrap(actor)
    if not a then return nil, nil end
    local ok, full = pcall(function() return a:GetClass():GetFullName() end)
    if ok and type(full) == "string" then
        local path = full:match("%s(.+)$") or full
        local short = path:match("%.([^%.]+)$") or path
        return path, short
    end
    return nil, nil
end

local function is_partial_item_path(itemTypePath, blueprintPath)
    local p = (tostring(itemTypePath or "") .. " " .. tostring(blueprintPath or "")):lower()
    if p:find("/minables/", 1, true)
        or p:find("/intermediates/", 1, true)
        or p:find("/composites/", 1, true)
        or p:find("/gases/", 1, true)
        or p:find("canister", 1, true)
        or p:find("tetherbundle", 1, true)
        or p:find("filter", 1, true)
        or p:find("jumpjet", 1, true)
        or p:find("oxygen_tank", 1, true) then
        return true
    end
    return false
end

function reader.find_jetpack_fuel_canister(actor)
    local a = unwrap(actor)
    if not a then return nil end
    local bpPath = extract_class_path(a) or ""
    if not bpPath:lower():find("jetpack", 1, true) then
        return nil
    end

    local sc = reader.get_slots_component(a)
    local slotsCdo = reader.get_slots_cdo()
    if not sc or not slotsCdo then return nil end

    local slotNames = discover_slot_names(sc)
    for _, sn in ipairs(slotNames) do
        local sref = make_valid_slot_ref(sc, sn)
        if sref then
            local okP, prim = pcall(function() return slotsCdo:GetSlotPrimaryItem(sref) end)
            local child = okP and unwrap(prim) or nil
            if child then
                return child
            end
        end
    end
    return nil
end

local function read_item_state(actor, bpPath)
    local info = {
        itemTypePath = nil,
        storedSubItemTypePath = nil,
        amount = 1,
        maxAmount = 1,
        isStackableOrPartial = false,
        canisterFillRatio = nil
    }
    local a = unwrap(actor)
    if not a then return info end

    local okComp, rawComp = pcall(function() return a.ItemComponent end)
    local comp = okComp and unwrap(rawComp) or nil

    local fullness = 1.0
    local isContainer = false

    if comp then
        pcall(function()
            local it = unwrap(comp.ItemType)
            if it then
                local full = it:GetFullName()
                info.itemTypePath = full:match("%s(.+)$") or full
            end
        end)

        pcall(function()
            local sub = unwrap(comp.storedSubItemType)
            if sub then
                local full = sub:GetFullName()
                info.storedSubItemTypePath = full:match("%s(.+)$") or full
            end
        end)

        pcall(function()
            local c = comp:IsContainer()
            if type(c) == "boolean" then isContainer = c end
        end)

        pcall(function()
            local f = comp:GetFullness()
            if type(f) == "number" then fullness = clamp01(f) end
        end)
    end

    local lowBp = tostring(bpPath or ""):lower()
    local lowIt = tostring(info.itemTypePath or ""):lower()

    -- 1) Jetpack with mounted hydrazine canister child
    if lowBp:find("jetpack", 1, true) or lowIt:find("jetpack", 1, true) then
        local fuelChild = reader.find_jetpack_fuel_canister(a)
        if fuelChild then
            local okFC, rawFC = pcall(function() return fuelChild.ItemComponent end)
            local fc = okFC and unwrap(rawFC) or nil
            if fc then
                local f = 1.0
                pcall(function()
                    local val = fc:GetFullness()
                    if type(val) == "number" then f = clamp01(val) end
                end)
                info.isStackableOrPartial = true
                info.canisterFillRatio = f
                info.amount = math.floor(f * 100 + 0.5)
                info.maxAmount = 100
                return info
            end
        end
    end

    -- 2) Battery charge ratio (exclude RTGs)
    if (lowBp:find("battery", 1, true) or lowIt:find("battery", 1, true))
        and not lowBp:find("rtg", 1, true) then
        local okPwr, pwrRaw = pcall(function() return a.PowerComponent or a.Power end)
        local pwr = okPwr and unwrap(pwrRaw) or nil
        if pwr then
            local cur, cap = nil, nil
            pcall(function() cur = pwr.CurrentCharge; cap = pwr.Capacity end)
            if type(cur) == "number" and type(cap) == "number" and cap > 0 then
                local ratio = clamp01(cur / cap)
                info.isStackableOrPartial = true
                info.canisterFillRatio = ratio
                info.amount = math.floor(ratio * 100 + 0.5)
                info.maxAmount = 100
                return info
            end
        end
    end

    -- 3) Containers & partial/stackable resources normalized to 0..100%
    if isContainer or is_partial_item_path(info.itemTypePath, bpPath) then
        info.isStackableOrPartial = true
        info.canisterFillRatio = fullness
        info.amount = math.floor(fullness * 100 + 0.5)
        info.maxAmount = 100
        return info
    end

    -- 4) Discrete tools, augments, RTGs, oxygenators, packaged items
    info.isStackableOrPartial = false
    info.canisterFillRatio = nil
    info.amount = 1
    info.maxAmount = 1
    return info
end

local function read_slot_actor(slotRef)
    if slotRef == nil then return nil end
    local slotsCdo = reader.get_slots_cdo()
    if not slotsCdo then return nil end

    local okValid, valid = pcall(function() return slotsCdo:SlotValid(slotRef) end)
    if not okValid or valid ~= true then return nil end

    local okPrim, prim = pcall(function() return slotsCdo:GetSlotPrimaryItem(slotRef) end)
    local primObj = okPrim and unwrap(prim) or nil
    if primObj then return primObj end

    local okList, list = pcall(function() return slotsCdo:GetSlotItems(slotRef) end)
    if okList and list ~= nil then
        local first = nil
        if type(list) == "table" then
            for _, elem in ipairs(list) do
                first = unwrap(elem)
                if first then break end
            end
        elseif type(list) == "userdata" then
            pcall(function()
                list:ForEach(function(_, elem)
                    if not first then first = unwrap(elem) end
                end)
            end)
        end
        if first then return first end
    end

    return nil
end

local function read_save_metadata()
    local saveName = nil
    local isCreative = false

    pcall(function()
        local gi = unwrap(FindFirstOf("AstroGameInstance"))
        if gi then
            local okFn, n = pcall(function() return gi:GetActiveSaveFileDescriptiveName() end)
            saveName = okFn and extract_fstring(n) or nil
            if not saveName then
                local okProp, p = pcall(function() return gi.ActiveSaveFileDescriptiveName end)
                saveName = okProp and extract_fstring(p) or nil
            end
        end
    end)

    pcall(function()
        local gs = unwrap(FindFirstOf("AstroGameState"))
        if gs then
            if not saveName then
                local okName, n = pcall(function() return gs.ActiveSaveName end)
                saveName = okName and extract_fstring(n) or nil
            end
            local okCr, cr = pcall(function() return gs:IsCreativeModeActive() end)
            if okCr and type(cr) == "boolean" then
                isCreative = cr
            end
        end
    end)

    return saveName, isCreative
end

local function build_empty_slots()
    local out = {}
    for _, def in ipairs(CANONICAL_SLOTS) do
        out[#out + 1] = {
            slotId = def.slotId,
            group = def.group,
            index = def.index,
            occupied = false,
            amount = 0,
            maxAmount = 1,
            isStackableOrPartial = false
        }
    end
    return out
end

function reader.capture_state(snapshotId, lastAck, isoUtcNow)
    local isSettled, pawn, backpack = reader.is_gameplay_settled()
    local slots = build_empty_slots()

    local vitals = {
        oxygenRatio = 1.0,
        powerRatio = 1.0,
        researchBytes = 0
    }
    local worldInfo = {
        inGameplay = isSettled,
        saveName = nil,
        isCreativeMode = false,
        playerName = "LocalPlayer"
    }

    if isSettled and pawn and backpack then
        local saveName, isCreative = read_save_metadata()
        worldInfo.saveName = saveName
        worldInfo.isCreativeMode = isCreative

        local deformTool = reader.get_deform_tool(backpack)

        pcall(function()
            local o2 = pawn.OxygenLevel or pawn.StoredOxygen
            if type(o2) == "number" then
                vitals.oxygenRatio = clamp01(o2)
            end
        end)
        pcall(function()
            local pwr = unwrap(backpack.PowerComponent or backpack.Power)
            if pwr and type(pwr.CurrentCharge) == "number" and type(pwr.Capacity) == "number" and pwr.Capacity > 0 then
                vitals.powerRatio = clamp01(pwr.CurrentCharge / pwr.Capacity)
            end
        end)
        vitals.researchBytes = reader.get_research_bytes(nil)

        for _, slot in ipairs(slots) do
            local _, slotRef = reader.resolve_slot_ref(backpack, deformTool, slot.slotId)
            local actor = read_slot_actor(slotRef)
            if actor then
                local bpPath, shortName = extract_class_path(actor)
                local itemMeta = read_item_state(actor, bpPath)
                slot.occupied = true
                slot.displayName = shortName
                slot.blueprintPath = bpPath
                slot.itemTypePath = itemMeta.itemTypePath
                slot.storedSubItemTypePath = itemMeta.storedSubItemTypePath
                slot.amount = itemMeta.amount
                slot.maxAmount = itemMeta.maxAmount
                slot.isStackableOrPartial = itemMeta.isStackableOrPartial
                slot.canisterFillRatio = itemMeta.canisterFillRatio
            end
        end
    end

    return {
        schemaVersion = 1,
        snapshotId = snapshotId,
        capturedAtUtc = isoUtcNow,
        world = worldInfo,
        vitals = vitals,
        slots = slots,
        lastAck = lastAck
    }
end

return reader
