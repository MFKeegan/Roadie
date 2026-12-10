-- Finds the mod's own folders using UE4SS's IterateGameDirectories().

local M = {}

local MOD_PATH = { "Binaries", "Win64", "ue4ss", "Mods", "Roadie" }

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

local function game_root()
    local ok, dirs = pcall(IterateGameDirectories)
    if not ok or type(dirs) ~= "table" or not dirs.Game then return nil end
    return dirs.Game
end

local function describe(parts)
    return "<Project>\\" .. table.concat(parts, "\\")
end

-- The mod folder: ...\ue4ss\Mods\Roadie
-- Returns (node, description) or (nil, description of where it looked).
function M.find_mod_dir()
    local game = game_root()
    if not game then return nil, "IterateGameDirectories unavailable" end
    return walk(game, MOD_PATH), describe(MOD_PATH)
end

-- A subfolder of a node, matched case-insensitively, or nil.
function M.child(node, name)
    return walk(node, { name })
end

M._walk = walk
return M
