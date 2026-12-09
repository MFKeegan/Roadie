-- Roadie: custom song loader for Stage Tour.
-- Runs as a UE4SS Lua mod: <Game>\<Project>\Binaries\Win64\ue4ss\Mods\Roadie\

local version = require("roadie.version")
local log = require("roadie.log")
local config = require("roadie.config")
local app = require("roadie.app")
local settings_menu = require("roadie.settings_menu")
local hooks = require("roadie.hooks")

log.info("Roadie %s loading", version)

local roadie = app.new()
roadie:rescan()

hooks.install({
    config = config,
    state = roadie,
    rescan = function() roadie:rescan() end,
    menu = settings_menu.new(roadie),
})
