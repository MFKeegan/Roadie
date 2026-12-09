-- Roadie: custom song loader for Stage Tour.
-- Runs as a UE4SS Lua mod: <Game>\<Project>\Binaries\Win64\ue4ss\Mods\Roadie\

local version = require("roadie.version")
local log = require("roadie.log")
local config = require("roadie.config")
local songs = require("roadie.songs")
local gamedirs = require("roadie.gamedirs")
local hooks = require("roadie.hooks")

log.info("Roadie %s loading", version)

local state = { songs = {} }

local function scan()
    local root, where = gamedirs.find_songs_dir()
    if not root then
        log.warn("Songs folder not found (%s). Create it and press %s to rescan.", where, config.rescan_key)
        state.songs = {}
        return
    end
    local found, problems = songs.scan(root)
    for _, p in ipairs(problems) do
        log.warn("Skipping %s: %s", p.folder, p.reason)
    end
    state.songs = found
    log.info("Found %d custom song(s) in %s", #found, where)
    for _, s in ipairs(found) do
        log.debug("  %s - %s [%s]", s.artist, s.name, s.id)
    end
end

scan()

hooks.install({
    config = config,
    state = state,
    rescan = scan,
})
