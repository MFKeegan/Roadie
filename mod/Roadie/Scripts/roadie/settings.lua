-- Player settings changed from the in-game "Roadie Settings" menu: the
-- player's own song folders. Saved as settings.ini in the mod folder. The
-- release doesn't ship that file, so upgrades never overwrite it.
--
--   [folders]
--   1 = D:\Clone Hero\Songs
--   2 = E:\More Songs
--
-- The number is the folder's id. Editing a folder's path keeps its id, so
-- its songs keep their ids too.

local ini = require("roadie.ini")

local M = {}

M.FILE_NAME = "settings.ini"

local HEADER = [[
; Roadie settings. The Roadie Settings menu in the game changes this file.
; You can also edit it by hand, then rescan in the game to apply.
; Each line under [folders] is: <id> = <full path to a songs folder>
]]

local function trim(s)
    return (s:gsub("^%s+", ""):gsub("%s+$", ""))
end

function M.new()
    return { folders = {} }
end

function M.copy(s)
    local out = M.new()
    for i, f in ipairs(s.folders) do out.folders[i] = { id = f.id, path = f.path } end
    return out
end

-- Cleans up a typed or pasted Windows path: trims it, drops the quotes
-- Explorer's "Copy as path" adds, uses backslashes, and drops a trailing
-- backslash except on a drive root. Returns the path, or nil + reason.
function M.normalize_path(path)
    if type(path) ~= "string" then return nil, "path must be text" end
    path = trim(path)
    if #path >= 2 and path:sub(1, 1) == '"' and path:sub(-1) == '"' then path = trim(path:sub(2, -2)) end
    if path == "" then return nil, "path is empty" end
    if path:find('[%c"<>|?*]') then return nil, "path has characters Windows doesn't allow in folder names" end
    path = path:gsub("/", "\\")
    local unc = path:sub(1, 2) == "\\\\"
    path = path:gsub("\\+", "\\")
    if unc then path = "\\" .. path end
    -- Windows drops trailing spaces from folder names, so "D:\Songs \ " is D:\Songs
    path = path:gsub("[%s\\]+$", "")
    if path:match("^%a:$") then path = path .. "\\" end
    if path:match("^%a:\\") then
        path = path:sub(1, 1):upper() .. path:sub(2)
    elseif not (unc and path:match("^\\\\[^\\]+\\[^\\]+")) then
        return nil, "use a full path, like D:\\Songs"
    end
    if path:find(":", 3, true) then return nil, "path has characters Windows doesn't allow in folder names" end
    return path
end

-- True when `inner` is `outer` or a folder inside it (paths already normalized).
function M.contains(outer, inner)
    outer, inner = outer:lower(), inner:lower()
    if outer == inner then return true end
    if outer:sub(-1) ~= "\\" then outer = outer .. "\\" end
    return inner:sub(1, #outer) == outer
end

-- Why `path` can't be added next to the existing folders (or nil if it can).
-- `reserved` is the mod's own Songs folder, which is always scanned.
local function conflict(s, path, except_id, reserved)
    if reserved and (M.contains(reserved, path) or M.contains(path, reserved)) then
        return "that overlaps Roadie's own Songs folder, which is always scanned"
    end
    for _, f in ipairs(s.folders) do
        if f.id ~= except_id then
            if f.path:lower() == path:lower() then return "that folder is already added" end
            if M.contains(f.path, path) then return "that folder is inside " .. f.path .. ", which is already added" end
            if M.contains(path, f.path) then return "that folder contains " .. f.path .. ", which is already added" end
        end
    end
    return nil
end

local function index_of(s, id)
    for i, f in ipairs(s.folders) do
        if f.id == id then return i end
    end
    return nil
end

function M.find_folder(s, id)
    local i = index_of(s, id)
    return i and s.folders[i] or nil
end

-- Returns the new folder, or nil + reason.
function M.add_folder(s, path, reserved)
    local p, err = M.normalize_path(path)
    if not p then return nil, err end
    local why = conflict(s, p, nil, reserved)
    if why then return nil, why end
    local id = 1
    for _, f in ipairs(s.folders) do
        if f.id >= id then id = f.id + 1 end
    end
    local folder = { id = id, path = p }
    s.folders[#s.folders + 1] = folder
    return folder
end

-- Returns the edited folder, or nil + reason.
function M.edit_folder(s, id, path, reserved)
    local i = index_of(s, id)
    if not i then return nil, "no song folder with id " .. tostring(id) end
    local p, err = M.normalize_path(path)
    if not p then return nil, err end
    local why = conflict(s, p, id, reserved)
    if why then return nil, why end
    s.folders[i].path = p
    return s.folders[i]
end

-- Returns the removed folder, or nil + reason.
function M.remove_folder(s, id)
    local i = index_of(s, id)
    if not i then return nil, "no song folder with id " .. tostring(id) end
    return table.remove(s.folders, i)
end

-- Returns (settings, problems). Bad lines are skipped and described in
-- problems, so one typo never loses the other folders.
function M.parse(text)
    local s, problems = M.new(), {}
    local data = ini.parse(text or "")
    local entries = {}
    for key, value in pairs(type(data.folders) == "table" and data.folders or {}) do
        local id = math.tointeger(tonumber(key))
        if id and id >= 1 then
            entries[#entries + 1] = { id = id, path = value }
        else
            problems[#problems + 1] = string.format("[folders] '%s' is not a folder id (use 1, 2, 3, ...)", key)
        end
    end
    table.sort(entries, function(a, b) return a.id < b.id end)
    for _, e in ipairs(entries) do
        local p, err = M.normalize_path(e.path)
        if p then err = conflict(s, p) end
        if err then
            problems[#problems + 1] = string.format("[folders] %d = %s: %s", e.id, e.path, err)
        else
            s.folders[#s.folders + 1] = { id = e.id, path = p }
        end
    end
    table.sort(problems)
    return s, problems
end

function M.serialize(s)
    local lines = { HEADER, "[folders]" }
    for _, f in ipairs(s.folders) do
        lines[#lines + 1] = string.format("%d = %s", f.id, f.path)
    end
    return table.concat(lines, "\n") .. "\n"
end

function M.read_file(path)
    local f, err = io.open(path, "rb")
    if not f then return nil, err end
    local text = f:read("a")
    f:close()
    return text
end

-- Writes to <path>.tmp first, so a crash mid-write never leaves a half file.
function M.write_file(path, text)
    local tmp = path .. ".tmp"
    local f, err = io.open(tmp, "wb")
    if not f then return nil, err end
    f:write(text)
    f:close()
    os.remove(path) -- os.rename can't replace a file on Windows
    local ok, rerr = os.rename(tmp, path)
    if not ok then return nil, rerr end
    return true
end

local function missing(err)
    return tostring(err):find("No such file", 1, true) ~= nil
end

-- Returns (settings, problems). A missing file is not a problem: it just
-- means the player hasn't changed anything yet.
function M.load(path, read)
    read = read or M.read_file
    local text, err = read(path)
    if not text and missing(err) then
        -- a save that stopped between removing the old file and renaming the new one
        text, err = read(path .. ".tmp")
        if not text and missing(err) then return M.new(), {} end
    end
    if not text then return M.new(), { "could not read " .. path .. ": " .. tostring(err) } end
    return M.parse(text)
end

-- Returns true, or nil + reason.
function M.save(s, path, write)
    write = write or M.write_file
    local ok, err = write(path, M.serialize(s))
    if not ok then return nil, "could not save " .. path .. ": " .. tostring(err) end
    return true
end

return M
