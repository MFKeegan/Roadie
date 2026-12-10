-- What the in-game "Roadie Settings" menu does, apart from drawing it.
-- hooks.lua will connect the game's widgets to these once the game is out
-- (see its TODOs); until then they are tested on their own.
--
-- Every action returns { ok = true|false, message = "<text to show>" } and,
-- when it succeeds, `folder` for the folder it changed. Changes are saved
-- to settings.ini straight away. Songs update on the next rescan.

local settings = require("roadie.settings")

local M = {}
M.__index = M

function M.new(app)
    return setmetatable({ app = app }, M)
end

-- Rows for the folder list. Roadie's own Songs folder comes first and can't
-- be edited or removed; then the player's folders in the order added.
-- Each row: { id, path, builtin, scanned, songs, error }. scanned is false
-- for a folder added or edited since the last rescan; songs and error are
-- from the last rescan.
function M:folders()
    local app = self.app
    local function row(id, path, builtin)
        local last = app.folders[id]
        local scanned = last ~= nil and last.path == path
        return {
            id = id,
            path = path,
            builtin = builtin,
            scanned = scanned,
            songs = scanned and last.songs or nil,
            error = scanned and last.error or nil,
        }
    end
    local rows = { row(app.BUILTIN_ID, app.songs_dir, true) }
    for _, f in ipairs(app.settings.folders) do
        rows[#rows + 1] = row(f.id, f.path, false)
    end
    return rows
end

local function failed(message) return { ok = false, message = message } end

-- Changes a copy of the settings and keeps it only if it saves.
local function change(self, edit, describe)
    local copy = settings.copy(self.app.settings)
    local folder, err = edit(copy)
    if not folder then return failed(err) end
    local ok, serr = self.app:save_settings(copy)
    if not ok then return failed(serr) end
    self.app.settings = copy
    return { ok = true, message = describe(folder), folder = folder }
end

local function builtin(self, id)
    return id == self.app.BUILTIN_ID
end

function M:add_folder(path)
    return change(self, function(s) return settings.add_folder(s, path, self.app.songs_dir) end,
        function(f) return "Added " .. f.path .. ". Rescan to load its songs." end)
end

function M:edit_folder(id, path)
    if builtin(self, id) then return failed("Roadie's own Songs folder can't be changed") end
    return change(self, function(s) return settings.edit_folder(s, id, path, self.app.songs_dir) end,
        function(f) return "Changed to " .. f.path .. ". Rescan to load its songs." end)
end

function M:remove_folder(id)
    if builtin(self, id) then return failed("Roadie's own Songs folder can't be removed") end
    return change(self, function(s) return settings.remove_folder(s, id) end,
        function(f) return "Removed " .. f.path .. ". Rescan to update the song list." end)
end

-- Rereads settings.ini and scans every folder.
-- TODO(launch): a big library can take seconds to scan. If that stalls the
-- game, run it off the game thread and show progress.
function M:rescan()
    self.app:rescan()
    local message = string.format("Found %d song(s)", #self.app.songs)
    if #self.app.problems > 0 then
        message = message .. string.format(", skipped %d folder(s) with problems", #self.app.problems)
    end
    return { ok = true, message = message, songs = #self.app.songs, problems = #self.app.problems }
end

return M
