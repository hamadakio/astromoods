-- Windows-safe atomic JSON file IPC helper
local json = require("json")
local ipc = {}

function ipc.ensure_dir(dir)
    os.execute(string.format('if not exist "%s" mkdir "%s"', dir, dir))
end

function ipc.read_json(path)
    local f = io.open(path, "rb")
    if not f then return nil end
    local content = f:read("*a")
    f:close()
    if not content or #content == 0 then return nil end
    return json.decode(content)
end

-- On Windows, os.rename fails if the target file already exists.
-- We write to .tmp, close, remove previous target, and rename with small retries.
function ipc.write_json(path, tbl)
    local ok, payload = pcall(json.encode, tbl)
    if not ok or not payload then return false end

    local tmp = path .. ".tmp"
    local f = io.open(tmp, "wb")
    if not f then return false end
    f:write(payload)
    f:flush()
    f:close()

    for _ = 1, 5 do
        os.remove(path)
        local renamed = os.rename(tmp, path)
        if renamed then
            return true
        end
    end

    os.remove(tmp)
    return false
end

function ipc.iso_utc_now()
    return os.date("!%Y-%m-%dT%H:%M:%SZ")
end

function ipc.unix_ms_now()
    return math.floor(os.time() * 1000)
end

return ipc
