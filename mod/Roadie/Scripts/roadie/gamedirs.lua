-- Finds the songs folder using UE4SS's IterateGameDirectories().

local M = {}

local DEFAULT_PATH = { "Binaries", "Win64", "ue4ss", "Mods", "Roadie", "Songs" }

local function walk(node, parts)
    for _, part in ipairs(parts) do
        if type(node) ~= "table" then return nil end
        local nextNode = node[part]
        if nextNode == nil then
            -- folder names can differ in case on Windows
            for k, v in pairs(node) do
                if type(k) == "string" and k:lower() == part:lower() then nextNode = v break end
            end
        end
        node = nextNode
    end
    return type(node) == "table" and node or nil
end

-- Songs live next to the mod: ...\ue4ss\Mods\Roadie\Songs
-- Returns (node, description) or (nil, description of where it looked).
function M.find_songs_dir()
    local ok, dirs = pcall(IterateGameDirectories)
    if not ok or type(dirs) ~= "table" or not dirs.Game then
        return nil, "IterateGameDirectories unavailable"
    end

    local node = walk(dirs.Game, DEFAULT_PATH)
    return node, "<Project>\\" .. table.concat(DEFAULT_PATH, "\\")
end

M._walk = walk
return M
