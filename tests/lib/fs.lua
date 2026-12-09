-- Filesystem helpers for tests, using only the Lua standard library plus
-- shell commands (no LuaFileSystem). Works on Windows and Linux.

local M = {}

M.windows = package.config:sub(1, 1) == "\\"
M.sep = M.windows and "\\" or "/"

local function q(p) return '"' .. p .. '"' end

function M.join(...)
    return (table.concat({ ... }, M.sep):gsub("[/\\]+", M.sep))
end

local function run(cmd)
    local ok = os.execute(cmd)
    return ok == true or ok == 0
end
M.run = run

function M.capture(cmd)
    local p = assert(io.popen(cmd))
    local out = p:read("a")
    p:close()
    return out
end

-- Folders this process created, so repeated writes don't spawn a shell each time.
local made = {}

function M.mkdir(path)
    if made[path] then return end
    made[path] = true
    if M.windows then
        run("if not exist " .. q(path) .. " mkdir " .. q(path))
    else
        run("mkdir -p " .. q(path))
    end
end

function M.rmrf(path)
    for p in pairs(made) do
        if p == path or p:sub(1, #path + 1) == path .. M.sep then made[p] = nil end
    end
    if M.windows then
        run("if exist " .. q(path) .. " rmdir /s /q " .. q(path) .. " 2>nul")
    else
        run("rm -rf " .. q(path))
    end
end

function M.exists(path)
    local f = io.open(path, "rb")
    if f then f:close() return true end
    if M.windows then return run("if exist " .. q(path) .. "\\* (exit 0) else (exit 1)") end
    return run("test -d " .. q(path))
end

function M.write(path, content)
    M.mkdir(path:match("^(.*)[/\\][^/\\]+$"))
    local f = assert(io.open(path, "wb"))
    f:write(content or "")
    f:close()
end

function M.read(path)
    local f = io.open(path, "rb")
    if not f then return nil end
    local s = f:read("a")
    f:close()
    return s
end

function M.remove(path) os.remove(path) end

function M.copy_dir(src, dst)
    M.mkdir(dst)
    if M.windows then
        run("xcopy " .. q(src) .. " " .. q(dst) .. " /e /i /q /y >nul")
    else
        run("cp -R " .. q(src) .. "/. " .. q(dst))
    end
end

local counter = 0
function M.tmpdir(prefix)
    counter = counter + 1
    local base = os.getenv("TEMP") or os.getenv("TMPDIR") or "/tmp"
    local name = string.format("%s-%d-%d-%d", prefix or "roadie-test", os.time(), math.random(1, 1e9), counter)
    local path = M.join(base, name)
    M.mkdir(path)
    return path
end

-- All directories and files under `root` (absolute paths), via two shell calls.
local function list_all(root)
    local dirs, files = {}, {}
    if M.windows then
        for line in M.capture("dir /s /b /a:d " .. q(root) .. " 2>nul"):gmatch("[^\r\n]+") do dirs[#dirs + 1] = line end
        for line in M.capture("dir /s /b /a:-d " .. q(root) .. " 2>nul"):gmatch("[^\r\n]+") do files[#files + 1] = line end
    else
        for line in M.capture("find " .. q(root) .. " -mindepth 1 -type d"):gmatch("[^\n]+") do dirs[#dirs + 1] = line end
        for line in M.capture("find " .. q(root) .. " -mindepth 1 -type f"):gmatch("[^\n]+") do files[#files + 1] = line end
    end
    return dirs, files
end

-- Builds a table shaped like UE4SS's IterateGameDirectories() output:
-- subfolders keyed by name; `__files` = { { __name, __absolute_path } }.
function M.tree(root)
    root = root:gsub("[/\\]+$", "")
    local nodes = { [""] = { __files = {}, __name = root:match("([^/\\]+)$"), __absolute_path = root } }
    local dirs, files = list_all(root)
    table.sort(dirs, function(a, b) return #a < #b end) -- parents before children
    for _, d in ipairs(dirs) do
        local rel = d:sub(#root + 2)
        local parent, name = rel:match("^(.*)[/\\]([^/\\]+)$")
        if not parent then parent, name = "", rel end
        local node = { __files = {}, __name = name, __absolute_path = d }
        nodes[rel] = node
        local p = nodes[parent]
        if p then p[name] = node end
    end
    for _, f in ipairs(files) do
        local rel = f:sub(#root + 2)
        local parent, name = rel:match("^(.*)[/\\]([^/\\]+)$")
        if not parent then parent, name = "", rel end
        local p = nodes[parent]
        if p then table.insert(p.__files, { __name = name, __absolute_path = f }) end
    end
    return nodes[""]
end

-- Recursive list of spec files (relative paths with forward slashes).
function M.find_specs(root)
    local _, files = list_all(root)
    local out = {}
    for _, f in ipairs(files) do
        if f:match("_spec%.lua$") then out[#out + 1] = f end
    end
    table.sort(out)
    return out
end

return M
