-- Lists folders outside the game, such as the player's own song folders,
-- in the shape UE4SS's IterateGameDirectories() uses for the game's own
-- folders: subfolders keyed by name, and `__files` = { { __name, __absolute_path } }.
--
-- Plain Lua can't list a folder, so this runs `dir` (Windows) or `find`
-- (elsewhere, for the tests) once per folder and reads the output.
--
-- TODO(launch): check in the game that io.popen works under UE4SS and
-- doesn't flash a console window. Folder names with non-ASCII characters
-- also need checking: `dir` prints in the console code page, but io.open
-- expects the ANSI one.

local M = {}

M.windows = package.config:sub(1, 1) == "\\"

-- Output markers. Windows paths can't contain '?', and every path `dir` and
-- `find` print starts with the folder's own path, so markers never clash.
local DIRS, FILES, MISSING = "?D", "?F", "?M"

-- "D:\Songs\" -> "D:\Songs", "D:\" -> "D:", "/" -> ""
local function strip_trailing(path)
    return (path:gsub("[/\\]+$", ""))
end

-- The shell command that lists everything under `path`.
function M.command(path, windows)
    if windows then
        local q = '"' .. path .. '"'
        local any = '"' .. strip_trailing(path) .. '\\*"'
        return "if exist " .. any .. " (echo " .. DIRS .. "& dir /s /b /a:d " .. q .. " 2>nul& echo " .. FILES
            .. "& dir /s /b /a:-d " .. q .. " 2>nul) else (echo " .. MISSING .. ")"
    end
    local q = "'" .. path:gsub("'", "'\\''") .. "'"
    return "if [ -d " .. q .. " ]; then echo '" .. DIRS .. "'; find " .. q .. " -mindepth 1 -type d 2>/dev/null; echo '"
        .. FILES .. "'; find " .. q .. " -mindepth 1 -type f 2>/dev/null; else echo '" .. MISSING .. "'; fi"
end

-- Builds the tree from the command's output. Returns the root node, or nil + reason.
function M.parse_listing(path, output, sep)
    local base = strip_trailing(path)
    local prefix = (base .. sep):lower()
    local root = { __files = {}, __name = base:match("([^/\\]+)$") or base, __absolute_path = path }
    local nodes = { [""] = root }
    local dirs, files, list = {}, {}, nil
    for line in output:gmatch("[^\r\n]+") do
        if line == MISSING then return nil, "folder not found" end
        if line == DIRS then
            list = dirs
        elseif line == FILES then
            list = files
        elseif list and line:sub(1, #prefix):lower() == prefix then
            list[#list + 1] = line:sub(#prefix + 1)
        end
    end
    if not list then return nil, "could not list the folder" end

    local function split(rel)
        local parent, name = rel:match("^(.*)[/\\]([^/\\]+)$")
        if parent then return parent, name end
        return "", rel
    end
    table.sort(dirs, function(a, b) return #a < #b end) -- parents before children
    for _, rel in ipairs(dirs) do
        local parent, name = split(rel)
        local node = { __files = {}, __name = name, __absolute_path = base .. sep .. rel }
        nodes[rel] = node
        if nodes[parent] then nodes[parent][name] = node end
    end
    for _, rel in ipairs(files) do
        local parent, name = split(rel)
        local node = nodes[parent]
        if node then node.__files[#node.__files + 1] = { __name = name, __absolute_path = base .. sep .. rel } end
    end
    return root
end

-- Runs a command and returns its output, or nil + reason.
function M.capture(cmd)
    if not io.popen then return nil, "io.popen is not available" end
    local p, err = io.popen(cmd)
    if not p then return nil, err end
    local out = p:read("a")
    p:close()
    return out
end

-- cmd replaces %NAME% with an environment variable's value even inside
-- quotes, and there's no reliable way to escape it on a command line.
-- Returns the first such NAME in the path, if any. Any two '%' can pair up,
-- since cmd leaves an unknown %NAME% alone and reads on from its second '%'.
function M.expanding_variable(path, getenv)
    getenv = getenv or os.getenv
    local marks = {}
    for i in path:gmatch("()%%") do marks[#marks + 1] = i end
    for a = 1, #marks - 1 do
        local name = path:sub(marks[a] + 1, marks[a + 1] - 1)
        if name ~= "" and getenv(name) then return name end
    end
    return nil
end

-- Returns the folder's tree, or nil + reason. `capture` can be replaced in tests.
function M.tree(path, capture)
    capture = capture or M.capture
    local var = M.windows and M.expanding_variable(path) or nil
    if var then
        return nil, "Windows reads %" .. var .. "% in this path as a setting; rename the folder to remove the % signs"
    end
    local out, err = capture(M.command(path, M.windows))
    if not out then return nil, err end
    return M.parse_listing(path, out, M.windows and "\\" or "/")
end

return M
