-- Game integration. Everything here depends on Stage Tour's internals,
-- which are not known until the game is out. See docs/development.md.

local log = require("roadie.log")

local M = {}

function M.install(ctx)
    -- Rescan the songs folder in-game.
    local key = type(Key) == "table" and Key[ctx.config.rescan_key] or nil
    if key then
        RegisterKeyBind(key, function()
            ExecuteInGameThread(function() ctx.rescan() end)
        end)
    else
        log.warn("Unknown rescan_key '%s'", tostring(ctx.config.rescan_key))
    end

    -- TODO(launch): add custom songs to the game's song list.
    -- Find the function that builds the song list (UE4SS Live View, FModel),
    -- then hook it, for example:
    --
    --   RegisterHook("/Script/<Module>.<Class>:<Function>", function(self, ...)
    --       for _, song in ipairs(ctx.state.songs) do
    --           -- create/append an entry the game understands
    --       end
    --   end)

    -- TODO(launch): when a custom song is selected, load its chart and audio
    -- from song.chart / song.audio instead of the game's packaged assets.

    -- TODO(launch): add a "Roadie Settings" entry to the main menu. Its screen
    -- shows ctx.menu:folders() and calls ctx.menu's add_folder(path),
    -- edit_folder(id, path), remove_folder(id) and rescan(), showing each
    -- result's message. Each folder row also shows its song count or error.
    -- Still to find out: how to add a main menu entry and a screen (a new
    -- widget, or reuse one of the game's), and whether a text box or a
    -- folder browser is easier for picking a folder. Until then, players
    -- edit settings.ini by hand and press the rescan key.

    log.info("Hooks installed (song list integration not implemented yet)")
end

return M
