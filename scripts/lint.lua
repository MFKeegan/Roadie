-- Runs luacheck on every Lua file in mod/ and tests/.
-- Works without LuaFileSystem (luacheck only needs it for directory walking,
-- which this script does itself), so it runs on Windows without a C compiler.
--
--   luarocks install argparse
--   luarocks install luacheck --deps-mode=none     (Windows, no compiler)
--   luarocks install luacheck                      (Linux/CI)
--   lua scripts/lint.lua

local windows = package.config:sub(1, 1) == "\\"

if not pcall(require, "lfs") then
    package.preload.lfs = function()
        return {
            _VERSION = "stub",
            attributes = function(path, what)
                local f = io.open(path, "rb")
                if not f then return nil end
                f:close()
                local attrs = { mode = "file", modification = 0 }
                if what then return attrs[what] end
                return attrs
            end,
            currentdir = function() return "." end,
            dir = function() error("lfs stub: directory walking not supported; pass files") end,
            mkdir = function() return nil, "lfs stub" end,
        }
    end
end

local function capture(cmd)
    local p = assert(io.popen(cmd))
    local out = p:read("a")
    p:close()
    return out
end

-- Relative paths with forward slashes, so .luacheckrc's files["tests/"] rules match.
local cwd = windows and capture("cd"):gsub("[\r\n]+$", "") or nil
local files = {}
for _, dir in ipairs({ "mod", "tests", "scripts" }) do
    local cmd = windows and ('dir /s /b "' .. dir .. '\\*.lua" 2>nul') or ('find ' .. dir .. ' -name "*.lua"')
    for line in capture(cmd):gmatch("[^\r\n]+") do
        if cwd and line:sub(1, #cwd + 1):lower() == (cwd .. "\\"):lower() then line = line:sub(#cwd + 2) end
        files[#files + 1] = (line:gsub("\\", "/"))
    end
end
table.sort(files)

-- luacheck's CLI reads `arg`; hand it the file list.
arg = { [0] = "luacheck", "--no-cache", table.unpack(files) } -- luacheck: ignore
require("luacheck.main")
