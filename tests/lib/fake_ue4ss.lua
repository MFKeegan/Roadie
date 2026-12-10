-- A simulated UE4SS runtime for end-to-end tests without the game.
--
-- It builds a fake game install on disk, loads a mod the way UE4SS does
-- (Mods/<name>/enabled.txt + Scripts/main.lua, Scripts on package.path),
-- and provides the UE4SS globals Roadie uses. Tests drive it by pressing
-- keys, running queued game-thread work, and firing hooks.
--
-- What it can't tell us: anything about Stage Tour itself, or how the real
-- UE4SS behaves where it differs from this model. See docs/testing.md.

local fs = require("lib.fs")

local Host = {}
Host.__index = Host

local PROJECT = "StageTour" -- placeholder until the real project name is known

local KEYS = {}
for i = 1, 12 do KEYS["F" .. i] = 0x6F + i end
for c = string.byte("A"), string.byte("Z") do KEYS[string.char(c)] = c end

local GLOBALS = {
    "IterateGameDirectories", "RegisterKeyBind", "ExecuteInGameThread", "RegisterHook",
    "NotifyOnNewObject", "LoopAsync", "StaticFindObject", "FindFirstOf", "FindAllOf", "Key", "print",
}

-- Creates <tmp>/<Game>/<Project>/Binaries/Win64/ue4ss/Mods.
function Host.new()
    local self = setmetatable({}, Host)
    self.root = fs.tmpdir("roadie-e2e")
    self.project_dir = fs.join(self.root, "STAGE TOUR", PROJECT)
    self.win64 = fs.join(self.project_dir, "Binaries", "Win64")
    self.mods_dir = fs.join(self.win64, "ue4ss", "Mods")
    fs.mkdir(self.mods_dir)
    fs.write(fs.join(self.win64, PROJECT .. "-Win64-Shipping.exe"), "")
    self.log = {}
    self.keybinds = {}
    self.hooks = {}
    self.game_thread = {}
    self.loaded = {}
    return self
end

function Host:mod_dir(name) return fs.join(self.mods_dir, name) end

-- Installs a mod folder (e.g. the repo's mod/Roadie) into ue4ss/Mods.
function Host:install_mod_from(src, name)
    fs.copy_dir(src, self:mod_dir(name))
end

function Host:install_globals()
    self.saved = {}
    for _, g in ipairs(GLOBALS) do self.saved[g] = _G[g] end
    local host = self
    _G.Key = KEYS
    _G.print = function(...)
        local parts = table.pack(...)
        for i = 1, parts.n do parts[i] = tostring(parts[i]) end
        local line = table.concat(parts, "\t"):gsub("\n$", "")
        table.insert(host.log, line)
    end
    _G.IterateGameDirectories = function()
        host.iterate_calls = (host.iterate_calls or 0) + 1
        return { Game = fs.tree(host.project_dir) }
    end
    _G.RegisterKeyBind = function(key, modifiers, fn)
        if fn == nil then fn, modifiers = modifiers, nil end
        table.insert(host.keybinds, { key = key, modifiers = modifiers, fn = fn })
    end
    _G.ExecuteInGameThread = function(fn) table.insert(host.game_thread, fn) end
    _G.RegisterHook = function(path, pre, post)
        local id = #host.hooks + 1
        host.hooks[id] = { path = path, pre = pre, post = post }
        return id, id
    end
    _G.NotifyOnNewObject = function() end
    _G.LoopAsync = function() end
    _G.StaticFindObject = function() return { IsValid = function() return false end } end
    _G.FindFirstOf = function() return nil end
    _G.FindAllOf = function() return nil end
end

function Host:restore_globals()
    if not self.saved then return end
    for _, g in ipairs(GLOBALS) do _G[g] = self.saved[g] end
    self.saved = nil
end

local function clear_modules()
    for k in pairs(package.loaded) do
        if k == "roadie" or k:match("^roadie%.") then package.loaded[k] = nil end
    end
end

-- Loads a mod like UE4SS: skipped without enabled.txt; errors are logged, not thrown.
function Host:load_mod(name)
    local dir = self:mod_dir(name)
    if not fs.read(fs.join(dir, "enabled.txt")) then
        table.insert(self.log, "[UE4SS] Mod '" .. name .. "' not enabled, skipping")
        return false
    end
    local saved_path = package.path
    package.path = fs.join(dir, "Scripts", "?.lua") .. ";" .. fs.join(self.mods_dir, "shared", "?.lua") .. ";" .. saved_path
    clear_modules()
    if not self.saved then self:install_globals() end
    local ok, err = pcall(dofile, fs.join(dir, "Scripts", "main.lua"))
    package.path = saved_path
    if not ok then
        table.insert(self.log, "[UE4SS] [Lua] error in mod '" .. name .. "': " .. tostring(err))
        return false
    end
    self.loaded[name] = true
    return true
end

-- Requires one of a mod's modules from its installed Scripts folder, to drive
-- parts the game can't reach yet (like the settings menu before its UI exists).
function Host:require_from(name, module)
    local saved_path = package.path
    package.path = fs.join(self:mod_dir(name), "Scripts", "?.lua") .. ";" .. saved_path
    local ok, result = pcall(require, module)
    package.path = saved_path
    if not ok then error(result, 2) end
    return result
end

-- Simulates a key press, then runs any game-thread work it queued.
function Host:press(key_name)
    local code = KEYS[key_name]
    local fired = 0
    for _, kb in ipairs(self.keybinds) do
        if kb.key == code then kb.fn() fired = fired + 1 end
    end
    self:tick()
    return fired
end

-- Runs queued ExecuteInGameThread callbacks (like one game frame).
function Host:tick()
    local queue = self.game_thread
    self.game_thread = {}
    for _, fn in ipairs(queue) do
        local ok, err = pcall(fn)
        if not ok then table.insert(self.log, "[UE4SS] [Lua] error in game thread: " .. tostring(err)) end
    end
end

function Host:log_text() return table.concat(self.log, "\n") end
function Host:clear_log() self.log = {} end

function Host:log_lines(pattern)
    local out = {}
    for _, l in ipairs(self.log) do if l:find(pattern, 1, true) then out[#out + 1] = l end end
    return out
end

function Host:errors() return self:log_lines("[Lua] error") end

-- Writes a song folder into the installed Roadie Songs folder.
-- spec = { ini = "<text>" | false, files = { "notes.mid", "song.ogg", ... } }
function Host:add_song(folder, spec)
    spec = spec or {}
    local dir = fs.join(self:mod_dir("Roadie"), "Songs", folder)
    fs.mkdir(dir)
    if spec.ini ~= false then
        fs.write(fs.join(dir, "song.ini"), spec.ini or ("[song]\nname = " .. folder .. "\nartist = Test Artist\n"))
    end
    for _, f in ipairs(spec.files or { "notes.mid", "song.ogg" }) do
        fs.write(fs.join(dir, f), "")
    end
    return dir
end

function Host:remove_song(folder)
    fs.rmrf(fs.join(self:mod_dir("Roadie"), "Songs", folder))
end

function Host:destroy()
    self:restore_globals()
    clear_modules()
    fs.rmrf(self.root)
end

return Host
