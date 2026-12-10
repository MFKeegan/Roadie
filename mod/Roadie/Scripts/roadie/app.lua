-- Roadie's running state: the player's settings and the songs found in
-- every song folder. main.lua makes one; hooks.lua and the Roadie Settings
-- menu (settings_menu.lua) use it.
--
-- Song folders:
--   id 0  Roadie's own Songs folder (Mods\Roadie\Songs), always scanned
--   1..n  the player's folders from settings.ini
--
-- Songs from the player's folders get ids like "2:Pack/Song", so two
-- folders can both hold a "Song" without clashing. ':' can't appear in a
-- Windows folder name.

local config = require("roadie.config")
local log = require("roadie.log")
local songs = require("roadie.songs")
local settings = require("roadie.settings")
local gamedirs = require("roadie.gamedirs")
local dirs = require("roadie.dirs")

local M = {}
M.__index = M

M.BUILTIN_ID = 0

-- deps replace the real file and folder access in tests: find_mod_dir,
-- list_dir, read_settings, write_settings, parse_ini, read_chart_metadata.
function M.new(deps)
    return setmetatable({
        deps = deps or {},
        settings = settings.new(),
        songs = {},
        problems = {},  -- { { folder, reason, source } }, folder as shown to the player
        folders = {},   -- last scan, by folder id: { path, songs, error }
        songs_dir = nil, -- full path of Roadie's own Songs folder
        settings_path = nil,
    }, M)
end

local function join(dir, name)
    local sep = dir:find("\\", 1, true) and "\\" or "/"
    return (dir:gsub("[/\\]+$", "")) .. sep .. name
end

-- Finds the mod folder. Returns the Songs node (or nil) and where it looked.
function M:locate()
    local mod, where = (self.deps.find_mod_dir or gamedirs.find_mod_dir)()
    local songs_node = mod and gamedirs.child(mod, "Songs") or nil
    self.settings_path = mod and mod.__absolute_path and join(mod.__absolute_path, settings.FILE_NAME) or nil
    self.songs_dir = songs_node and songs_node.__absolute_path or nil
    if mod then where = where .. "\\Songs" end
    return songs_node, where
end

-- Reads settings.ini again. Returns the problems found in it.
function M:load_settings()
    if not self.settings_path then
        self.settings = settings.new()
        return {}
    end
    local s, problems = settings.load(self.settings_path, self.deps.read_settings)
    self.settings = s
    return problems
end

-- Saves `s` (default: the current settings). Returns true, or nil + reason.
function M:save_settings(s)
    if not self.settings_path then return nil, "can't find Roadie's mod folder to save settings in" end
    return settings.save(s or self.settings, self.settings_path, self.deps.write_settings)
end

-- Reloads settings and scans every song folder.
function M:rescan()
    local songs_node, where = self:locate()
    for _, p in ipairs(self:load_settings()) do
        log.warn("settings.ini: %s", p)
    end

    local found, problems, folders = {}, {}, {}

    local function add(id, path, node, label)
        local list, probs = songs.scan(node, self.deps.parse_ini, self.deps.read_chart_metadata)
        for _, p in ipairs(probs) do
            local shown = p.folder
            if id ~= M.BUILTIN_ID then shown = join(path, (p.folder:gsub("/", "\\"))) end
            problems[#problems + 1] = { folder = shown, reason = p.reason, source = id }
            log.warn("Skipping %s: %s", shown, p.reason)
        end
        for _, s in ipairs(list) do
            if id ~= M.BUILTIN_ID then s.id = id .. ":" .. s.id end
            s.source = id
            found[#found + 1] = s
        end
        folders[id] = { path = path, songs = #list }
        log.info("Found %d custom song(s) in %s", #list, label)
    end

    if songs_node then
        add(M.BUILTIN_ID, self.songs_dir, songs_node, where)
    else
        folders[M.BUILTIN_ID] = { path = self.songs_dir, songs = 0, error = "folder not found" }
        log.warn("Songs folder not found (%s). Create it and press %s to rescan.", where, config.rescan_key)
    end

    local list_dir = self.deps.list_dir or dirs.tree
    for _, f in ipairs(self.settings.folders) do
        local ok, node, err = pcall(list_dir, f.path)
        if not ok then node, err = nil, "unexpected error: " .. tostring(node) end
        if node then
            add(f.id, f.path, node, f.path)
        else
            folders[f.id] = { path = f.path, songs = 0, error = err }
            log.warn("Can't scan song folder %s: %s", f.path, tostring(err))
        end
    end

    self.songs, self.problems, self.folders = songs.sort(found), problems, folders
    if #self.settings.folders > 0 then
        log.info("%d custom song(s) in total", #found)
    end
    for _, s in ipairs(found) do
        log.debug("  %s - %s [%s]", s.artist, s.name, s.id)
    end
end

return M
