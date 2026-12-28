-- Minimal pure-Lua JSON encoder/decoder (zero external dependencies)
local json = {}

local escape_map = {
    ['"'] = '\\"',
    ['\\'] = '\\\\',
    ['\b'] = '\\b',
    ['\f'] = '\\f',
    ['\n'] = '\\n',
    ['\r'] = '\\r',
    ['\t'] = '\\t'
}

local function escape_str(s)
    return '"' .. s:gsub('[%z\1-\31\\"]', function(c)
        return escape_map[c] or string.format("\\u%04x", string.byte(c))
    end) .. '"'
end

local function is_array(t)
    local count = 0
    for k, _ in pairs(t) do
        if type(k) ~= "number" or k < 1 or math.floor(k) ~= k then
            return false
        end
        count = count + 1
    end
    return count == #t
end

local function encode_value(v)
    local tv = type(v)
    if v == nil then
        return "null"
    elseif tv == "boolean" then
        return v and "true" or "false"
    elseif tv == "number" then
        if v ~= v or v == math.huge or v == -math.huge then
            return "null"
        end
        return tostring(v)
    elseif tv == "string" then
        return escape_str(v)
    elseif tv == "table" then
        local out = {}
        if is_array(v) then
            for i = 1, #v do
                out[#out + 1] = encode_value(v[i])
            end
            return "[" .. table.concat(out, ",") .. "]"
        else
            for k, val in pairs(v) do
                if type(k) == "string" then
                    out[#out + 1] = escape_str(k) .. ":" .. encode_value(val)
                end
            end
            return "{" .. table.concat(out, ",") .. "}"
        end
    end
    return "null"
end

function json.encode(value)
    return encode_value(value)
end

-- Decoder
local function skip_ws(str, pos)
    local _, e = str:find("^[ \t\r\n]*", pos)
    return (e or pos - 1) + 1
end

local decode_value

local function decode_string(str, pos)
    local i = pos + 1
    local buf = {}
    local len = #str
    while i <= len do
        local c = str:sub(i, i)
        if c == '"' then
            return table.concat(buf), i + 1
        elseif c == '\\' then
            local nxt = str:sub(i + 1, i + 1)
            if nxt == 'n' then buf[#buf + 1] = '\n'; i = i + 2
            elseif nxt == 'r' then buf[#buf + 1] = '\r'; i = i + 2
            elseif nxt == 't' then buf[#buf + 1] = '\t'; i = i + 2
            elseif nxt == 'b' then buf[#buf + 1] = '\b'; i = i + 2
            elseif nxt == 'f' then buf[#buf + 1] = '\f'; i = i + 2
            elseif nxt == '"' or nxt == '\\' or nxt == '/' then buf[#buf + 1] = nxt; i = i + 2
            elseif nxt == 'u' then
                local hex = str:sub(i + 2, i + 5)
                local code = tonumber(hex, 16)
                if code and code < 128 then
                    buf[#buf + 1] = string.char(code)
                else
                    buf[#buf + 1] = '?'
                end
                i = i + 6
            else
                i = i + 2
            end
        else
            buf[#buf + 1] = c
            i = i + 1
        end
    end
    error("Unterminated JSON string")
end

local function decode_array(str, pos)
    local arr = {}
    pos = skip_ws(str, pos + 1)
    if str:sub(pos, pos) == ']' then
        return arr, pos + 1
    end
    while true do
        local val
        val, pos = decode_value(str, pos)
        arr[#arr + 1] = val
        pos = skip_ws(str, pos)
        local c = str:sub(pos, pos)
        if c == ']' then
            return arr, pos + 1
        elseif c == ',' then
            pos = skip_ws(str, pos + 1)
        else
            error("Expected ',' or ']' in JSON array at " .. pos)
        end
    end
end

local function decode_object(str, pos)
    local obj = {}
    pos = skip_ws(str, pos + 1)
    if str:sub(pos, pos) == '}' then
        return obj, pos + 1
    end
    while true do
        if str:sub(pos, pos) ~= '"' then
            error("Expected string key in JSON object at " .. pos)
        end
        local key
        key, pos = decode_string(str, pos)
        pos = skip_ws(str, pos)
        if str:sub(pos, pos) ~= ':' then
            error("Expected ':' in JSON object at " .. pos)
        end
        pos = skip_ws(str, pos + 1)
        local val
        val, pos = decode_value(str, pos)
        obj[key] = val
        pos = skip_ws(str, pos)
        local c = str:sub(pos, pos)
        if c == '}' then
            return obj, pos + 1
        elseif c == ',' then
            pos = skip_ws(str, pos + 1)
        else
            error("Expected ',' or '}' in JSON object at " .. pos)
        end
    end
end

decode_value = function(str, pos)
    pos = skip_ws(str, pos)
    local c = str:sub(pos, pos)
    if c == '"' then return decode_string(str, pos)
    elseif c == '{' then return decode_object(str, pos)
    elseif c == '[' then return decode_array(str, pos)
    elseif str:sub(pos, pos + 3) == "true" then return true, pos + 4
    elseif str:sub(pos, pos + 4) == "false" then return false, pos + 5
    elseif str:sub(pos, pos + 3) == "null" then return nil, pos + 4
    else
        local s, e = str:find("^-?%d+%.?%d*[eE]?[+-]?%d*", pos)
        if s then
            local num = tonumber(str:sub(s, e))
            if num ~= nil then
                return num, e + 1
            end
        end
        error("Unexpected token in JSON at " .. pos .. ": " .. str:sub(pos, pos + 10))
    end
end

function json.decode(str)
    if type(str) ~= "string" or #str == 0 then
        return nil
    end
    local ok, res = pcall(decode_value, str, 1)
    if ok then return res end
    return nil
end

return json
