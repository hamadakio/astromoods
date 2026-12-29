-- Astroneer AAstroMissionsManager reader, full catalog exporter & mutator for UE4SS (Game Thread only)
local missions = {}

local catalogExportedForSession = false
local lastExportedCount = 0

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

local function unwrap_val(v)
    if v == nil then return nil end
    local ok, inner = pcall(function()
        if type(v) == "userdata" and type(v.get) == "function" then
            return v:get()
        end
        return v
    end)
    return ok and inner or v
end

local function extract_str(val)
    if val == nil then return nil end
    val = unwrap_val(val)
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

local function format_title(missionId)
    if not missionId then return "Missão" end
    return missionId:gsub("_", " ")
end

local function clean_asset_path(raw)
    if not raw or type(raw) ~= "string" then return nil end
    local s = raw:gsub("^BlueprintGeneratedClass%s+", "")
                 :gsub("^Class%s+", "")
                 :gsub("^Object%s+", "")
                 :gsub("^%s+", "")
                 :gsub("%s+$", "")
    if #s == 0 or s == "None" then return nil end
    return s
end

local function short_name_from_path(path)
    if not path then return "" end
    local s = path:match("%.([^%.]+)$") or path
    s = s:gsub("_C$", ""):gsub("_IT$", ""):gsub("_BP$", ""):gsub("_", " ")
    return s
end

local function read_cdo_display_name(cleanPath)
    if not cleanPath then return nil end
    local dot = cleanPath:match("^(.+)%.([^%.]+)$")
    local clsName = cleanPath:match("%.([^%.]+)$")
    if not dot or not clsName then return nil end

    local disp = nil
    pcall(function()
        local cdoPath = dot .. ".Default__" .. clsName
        local cdo = StaticFindObject(cdoPath)
        cdo = unwrap(cdo)
        if cdo then
            disp = extract_str(cdo.Name)
        end
    end)
    return disp
end

local function extract_item_ref(val, rewardKind)
    if val == nil then return nil end
    local cleanPath = nil
    local dispName = nil

    pcall(function()
        local obj = unwrap(val)
        if obj then
            local okFn, fn = pcall(function() return obj:GetFullName() end)
            if okFn and type(fn) == "string" then
                cleanPath = clean_asset_path(fn)
            end
            if not dispName then
                dispName = extract_str(obj.Name)
            end
        end
    end)

    if not cleanPath then
        pcall(function()
            local raw = unwrap_val(val)
            if raw == nil then return end
            local s = nil
            if type(raw) == "string" then
                s = raw
            elseif type(raw) == "userdata" then
                if type(raw.GetAssetPathName) == "function" then
                    local ok, ap = pcall(function() return raw:GetAssetPathName() end)
                    if ok then s = extract_str(ap) end
                end
                if not s and raw.AssetPathName ~= nil then
                    s = extract_str(raw.AssetPathName)
                end
                if not s and type(raw.ToString) == "function" then
                    local ok, ts = pcall(function() return raw:ToString() end)
                    if ok then s = ts end
                end
            end
            cleanPath = clean_asset_path(s)
        end)
    end

    if not cleanPath then return nil end

    if not dispName or dispName == "None" then
        dispName = read_cdo_display_name(cleanPath)
    end
    if not dispName then
        dispName = short_name_from_path(cleanPath)
    end

    return {
        assetPath = cleanPath,
        displayName = dispName,
        quantity = 1,
        rewardKind = rewardKind or "Item"
    }
end

local function extract_enum_str(val)
    if val == nil then return nil end
    val = unwrap_val(val)
    if val == nil then return nil end
    if type(val) == "number" then
        return tostring(math.floor(val))
    end
    if type(val) == "string" then
        return (#val > 0 and val ~= "None") and val or nil
    end
    local s = extract_str(val)
    if s then return s end
    local num = tonumber(val)
    if num then return tostring(math.floor(num)) end
    return nil
end

local function read_string_array(arr)
    local out = {}
    if not arr then return out end
    pcall(function()
        if type(arr.ForEach) == "function" then
            arr:ForEach(function(_, elem)
                local s = extract_str(elem)
                if s then out[#out + 1] = s end
            end)
        end
    end)
    return out
end

local function add_unique_item(list, seen, ref)
    if not ref or not ref.assetPath then return end
    if not seen[ref.assetPath] then
        seen[ref.assetPath] = true
        list[#list + 1] = ref
    end
end

local function read_mission_data_entry(mid, data)
    local entry = {
        missionId = mid,
        title = format_title(mid),
        description = "",
        category = nil,
        themeName = nil,
        isEventMission = false,
        logPriority = 0,
        byteReward = 0,
        deliveryType = nil,
        reclaimableReward = false,
        keyItem = nil,
        objectives = {},
        rewardItems = {},
        researchRewards = {},
        cosmeticRewards = {},
        prerequisiteIds = {},
        nextMissionIds = {}
    }

    pcall(function()
        local t = extract_str(data.Title) or extract_str(data.MissionTitle)
        if t then entry.title = t end
    end)
    pcall(function()
        -- Note: System Era typo in FAstroMissionData is "Decription"
        local d = extract_str(data.Decription) or extract_str(data.Description)
        if d then entry.description = d end
    end)
    pcall(function()
        -- Note: System Era typo in FAstroMissionData is "MissionCatagory"
        entry.category = extract_enum_str(data.MissionCatagory) or extract_enum_str(data.MissionCategory)
    end)
    pcall(function() entry.themeName = extract_str(data.ThemeName) end)
    pcall(function() entry.isEventMission = (data.IsEventMission == true) end)
    pcall(function() entry.logPriority = math.floor(tonumber(data.MissionLogPriority) or 0) end)
    pcall(function() entry.byteReward = math.floor(tonumber(data.ByteRewardValue) or 0) end)
    pcall(function() entry.reclaimableReward = (data.bReclaimableReward == true) end)
    pcall(function() entry.deliveryType = extract_enum_str(data.DeliveryType) end)
    pcall(function() entry.keyItem = extract_item_ref(data.KeyItemType, "KeyItem") end)

    pcall(function()
        -- Note: System Era typo in FAstroMissionData is "PrerequisitMissions"
        local prereqs = read_string_array(data.PrerequisitMissions)
        if #prereqs == 0 then
            prereqs = read_string_array(data.PrerequisiteMissions)
        end
        entry.prerequisiteIds = prereqs
    end)
    pcall(function()
        entry.nextMissionIds = read_string_array(data.NextMissions)
    end)

    -- Objectives
    pcall(function()
        local objs = data.Objectives
        if objs and type(objs.ForEach) == "function" then
            objs:ForEach(function(_, oe)
                local o = unwrap_val(oe)
                if not o then return end

                local targets = {}
                local seenT = {}
                pcall(function() add_unique_item(targets, seenT, extract_item_ref(o.TargetType, "Target")) end)
                pcall(function() add_unique_item(targets, seenT, extract_item_ref(o.SecondaryTargetType, "Target")) end)
                pcall(function()
                    local tl = o.TargetTypeList
                    if tl and type(tl.ForEach) == "function" then
                        tl:ForEach(function(_, te) add_unique_item(targets, seenT, extract_item_ref(te, "Target")) end)
                    end
                end)
                pcall(function()
                    local stl = o.SecondaryTargetTypeList
                    if stl and type(stl.ForEach) == "function" then
                        stl:ForEach(function(_, te) add_unique_item(targets, seenT, extract_item_ref(te, "Target")) end)
                    end
                end)

                local oDesc = extract_str(o.Description) or extract_str(o.CustomTag) or ""
                local oGoal = tonumber(o.Goal) or 1
                if oGoal <= 0 then oGoal = 1 end

                local oType = nil
                local oPlanet = nil
                local oOpt = false
                local oHid = false
                pcall(function() oType = extract_enum_str(o.ObjectiveType) end)
                pcall(function() oPlanet = extract_enum_str(o.Planet) end)
                pcall(function() oOpt = (o.bIsOptional == true) end)
                pcall(function() oHid = (o.bIsHiddenObjective == true) end)

                entry.objectives[#entry.objectives + 1] = {
                    description = oDesc,
                    progress = 0,
                    goal = oGoal,
                    isComplete = false,
                    objectiveType = oType,
                    targetItems = targets,
                    planet = oPlanet,
                    isOptional = oOpt,
                    isHidden = oHid
                }
            end)
        end
    end)

    -- Physical Reward Items (TMap<TSubclassOf<UItemType>, int32>)
    pcall(function()
        local rewards = data.Rewards
        if rewards and type(rewards.ForEach) == "function" then
            rewards:ForEach(function(rk, rv)
                local ref = extract_item_ref(rk, "Item")
                if ref then
                    local qty = math.floor(tonumber(unwrap_val(rv)) or 1)
                    if qty < 1 then qty = 1 end
                    ref.quantity = qty
                    entry.rewardItems[#entry.rewardItems + 1] = ref
                end
            end)
        end
    end)

    -- Research / Schematic unlocks (TArray)
    pcall(function()
        local res = data.ResearchRewards
        if res and type(res.ForEach) == "function" then
            res:ForEach(function(_, re)
                local ref = extract_item_ref(re, "Research")
                if ref then
                    entry.researchRewards[#entry.researchRewards + 1] = ref
                end
            end)
        end
    end)

    -- Cosmetic / PlayFab rewards display names (TMap or TArray)
    pcall(function()
        local pf = data.PlayFabRewardsDisplayNames
        if pf and type(pf.ForEach) == "function" then
            pf:ForEach(function(k, v)
                local s = extract_str(v) or extract_str(k)
                if s then entry.cosmeticRewards[#entry.cosmeticRewards + 1] = s end
            end)
        end
    end)

    return entry
end

local function get_missions_manager()
    local ok, mm = pcall(FindFirstOf, "AstroMissionsManager")
    if ok then return unwrap(mm) end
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

function missions.reset_catalog_flag()
    catalogExportedForSession = false
end

function missions.export_catalog_if_needed(catalogPath, ipcModule, force)
    if catalogExportedForSession and not force then
        return false
    end

    local mm = get_missions_manager()
    if not mm then return false end

    local entries = {}
    local withTitle = 0
    local withDesc = 0
    local withRewards = 0

    local okMap = pcall(function()
        local allMap = mm.AllMissions
        if not allMap or type(allMap.ForEach) ~= "function" then return end

        allMap:ForEach(function(k, v)
            local mid = extract_str(k)
            if not mid then return end
            local data = unwrap_val(v)
            if not data then return end

            local entry = read_mission_data_entry(mid, data)
            entries[#entries + 1] = entry

            if entry.title and entry.title ~= format_title(mid) then withTitle = withTitle + 1 end
            if entry.description and #entry.description > 0 then withDesc = withDesc + 1 end
            if entry.byteReward > 0 or #entry.rewardItems > 0 or #entry.researchRewards > 0 or #entry.cosmeticRewards > 0 then
                withRewards = withRewards + 1
            end
        end)
    end)

    if not okMap or #entries == 0 then
        return false
    end

    local doc = {
        schemaVersion = 1,
        capturedAtUtc = ipcModule.iso_utc_now(),
        source = "UE4SS_LiveGame",
        missions = entries
    }

    ipcModule.write_json(catalogPath, doc)
    catalogExportedForSession = true
    lastExportedCount = #entries
    print(string.format("[AstroInventoryBridge] Catalogo de missoes exportado: %d missoes (%d com titulo, %d com descricao, %d com recompensas)\n",
        lastExportedCount, withTitle, withDesc, withRewards))
    return true
end

local function read_mission_state_entry(elem, statusStr)
    local info = nil
    pcall(function()
        local st = unwrap_val(elem)
        if not st then return end
        local mid = extract_str(st.missionId)
        if not mid then return end

        local evName = extract_str(st.Event)
        local theme = extract_str(st.ThemeName)
        local pending = false
        pcall(function() pending = st.bPendingReward == true end)

        local objectives = {}
        pcall(function()
            local olist = st.ObjectiveProgressList
            if olist and type(olist.ForEach) == "function" then
                olist:ForEach(function(_, oe)
                    local obj = unwrap_val(oe)
                    if not obj then return end
                    local prog = tonumber(obj.Progress) or 0
                    local goal = tonumber(obj.Goal) or 1
                    local desc = extract_str(obj.Description) or extract_str(obj.CustomTag) or "Objetivo"
                    local oType = nil
                    pcall(function() oType = extract_enum_str(obj.ObjectiveType) end)
                    local oOpt = false
                    local oHid = false
                    pcall(function() oOpt = (obj.bIsOptional == true) end)
                    pcall(function() oHid = (obj.bIsHiddenObjective == true) end)
                    objectives[#objectives + 1] = {
                        description = desc,
                        progress = prog,
                        goal = goal > 0 and goal or 1,
                        isComplete = (prog >= goal),
                        objectiveType = oType,
                        isOptional = oOpt,
                        isHidden = oHid
                    }
                end)
            end
        end)

        info = {
            missionId = mid,
            title = format_title(mid),
            status = statusStr,
            eventName = evName,
            themeName = theme,
            hasPendingReward = pending,
            byteReward = 0,
            objectives = objectives
        }
    end)
    return info
end

function missions.capture_missions()
    local mm = get_missions_manager()
    if not mm then return {} end

    local list = {}
    local seen = {}

    local function read_array(propName, statusStr)
        pcall(function()
            local arr = mm[propName]
            if arr and type(arr.ForEach) == "function" then
                arr:ForEach(function(_, elem)
                    local entry = read_mission_state_entry(elem, statusStr)
                    if entry and not seen[entry.missionId] then
                        seen[entry.missionId] = true
                        list[#list + 1] = entry
                    end
                end)
            end
        end)
    end

    read_array("ActiveMissions", "Active")
    read_array("CompletedMissions", "Completed")

    -- Enrich ByteRewardValue from AllMissions TMap for active/completed entries.
    -- Available missions + full descriptions/rewards/chains come from missions-catalog.json.
    pcall(function()
        local allMap = mm.AllMissions
        if allMap and type(allMap.ForEach) == "function" then
            local byId = {}
            for _, m in ipairs(list) do byId[m.missionId] = m end
            allMap:ForEach(function(k, v)
                local mid = extract_str(k)
                if not mid or not byId[mid] then return end
                local data = unwrap_val(v)
                local byteVal = 0
                pcall(function() byteVal = math.floor(tonumber(data.ByteRewardValue) or 0) end)
                if byteVal > 0 then
                    byId[mid].byteReward = byteVal
                end
            end)
        end
    end)

    return list
end

function missions.execute_command(cmd, pawn)
    local cmdId = cmd.commandId or ""
    local action = cmd.action or ""
    local payload = cmd.payload or {}
    local missionId = payload.missionId

    local mm = get_missions_manager()
    if not mm then
        return {
            commandId = cmdId,
            success = false,
            message = "AstroMissionsManager não encontrado no mundo atual.",
            errorCode = "NO_MISSIONS_MANAGER"
        }
    end

    local world = get_world(pawn)

    if action == "CompleteMission" then
        if type(missionId) ~= "string" or #missionId == 0 then
            return { commandId = cmdId, success = false, message = "missionId inválido.", errorCode = "INVALID_MISSION" }
        end

        local ok1 = pcall(function() mm:AuthorityCompleteMission(FName(missionId)) end)
        if not ok1 and world then
            ok1 = pcall(function() mm:TestCompleteMission(FName(missionId), world) end)
        end
        return {
            commandId = cmdId,
            success = ok1,
            message = ok1 and ("Missão concluída: " .. missionId) or ("Falha ao concluir missão: " .. missionId),
            errorCode = ok1 and nil or "COMPLETE_MISSION_FAILED"
        }

    elseif action == "ActivateMission" then
        if type(missionId) ~= "string" or #missionId == 0 then
            return { commandId = cmdId, success = false, message = "missionId inválido.", errorCode = "INVALID_MISSION" }
        end

        local ok1 = pcall(function() mm:AuthorityActivateMission(FName(missionId), "", true) end)
        if not ok1 and world then
            ok1 = pcall(function() mm:TestActivateMission(FName(missionId), world) end)
        end
        return {
            commandId = cmdId,
            success = ok1,
            message = ok1 and ("Missão ativada: " .. missionId) or ("Falha ao ativar missão: " .. missionId),
            errorCode = ok1 and nil or "ACTIVATE_MISSION_FAILED"
        }

    elseif action == "ClaimMissionReward" then
        if type(missionId) ~= "string" or #missionId == 0 then
            return { commandId = cmdId, success = false, message = "missionId inválido.", errorCode = "INVALID_MISSION" }
        end

        local ok1 = pcall(function() mm:AuthoritySetRewardClaimedMission(FName(missionId)) end)
        return {
            commandId = cmdId,
            success = ok1,
            message = ok1 and ("Recompensa marcada como resgatada: " .. missionId) or ("Falha ao resgatar recompensa: " .. missionId),
            errorCode = ok1 and nil or "CLAIM_REWARD_FAILED"
        }

    elseif action == "CompleteAllMissions" then
        if not world then
            return { commandId = cmdId, success = false, message = "UWorld indisponível.", errorCode = "NO_WORLD" }
        end
        local ok1 = pcall(function() mm:TestCompleteAllMissions(world) end)
        return {
            commandId = cmdId,
            success = ok1,
            message = ok1 and "Todas as missões concluídas!" or "Falha ao concluir todas as missões.",
            errorCode = ok1 and nil or "COMPLETE_ALL_FAILED"
        }
    end

    return {
        commandId = cmdId,
        success = false,
        message = "Comando de missão desconhecido: " .. tostring(action),
        errorCode = "UNKNOWN_MISSION_ACTION"
    }
end

return missions
