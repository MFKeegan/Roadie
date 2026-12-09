-- Minimal INI parser for song.ini files.
-- Section and key names are lowercased; values are trimmed strings.

local M = {}

local function trim(s)
    return (s:gsub("^%s+", ""):gsub("%s+$", ""))
end

function M.parse(text)
    local result = {}
    local section = nil
    text = text:gsub("^\239\187\191", "") -- strip UTF-8 BOM
    for line in (text .. "\n"):gmatch("([^\r\n]*)\r?\n") do
        line = trim(line)
        if line == "" or line:sub(1, 1) == ";" or line:sub(1, 1) == "#" then
            -- skip blank lines and comments
        else
            local name = line:match("^%[(.-)%]$")
            if name then
                section = trim(name):lower()
                result[section] = result[section] or {}
            else
                local key, value = line:match("^([^=]+)=(.*)$")
                if key then
                    local target = section and result[section] or result
                    target[trim(key):lower()] = trim(value)
                end
            end
        end
    end
    return result
end

function M.parse_file(path)
    local f, err = io.open(path, "rb")
    if not f then return nil, err end
    local text = f:read("a")
    f:close()
    return M.parse(text)
end

return M
