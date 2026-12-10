-- Minimal INI parser for song.ini files.
-- Section and key names are lowercased; values are trimmed strings.

local encoding = require("roadie.text")

local M = {}

local function trim(s)
    return (s:gsub("^%s+", ""):gsub("%s+$", ""))
end

function M.parse(text)
    local result = {}
    local section = nil
    text = encoding.to_utf8(text):gsub("^\239\187\191", "") -- strip UTF-8 BOM
    for line in (text .. "\n"):gmatch("([^\r\n]*)\r?\n") do
        line = trim(line)
        local first = line:sub(1, 1)
        -- skip blank lines and ; or # comments
        if line ~= "" and first ~= ";" and first ~= "#" then
            local name = line:match("^%[(.-)%]$")
            if name then
                section = trim(name):lower()
                -- a loose "song=" line earlier may have stored a string here
                if type(result[section]) ~= "table" then result[section] = {} end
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
