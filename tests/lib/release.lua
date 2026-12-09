-- Helpers shared by the release zip and installer tests.

local fs = require("lib.fs")

local M = {}

M.NULL = fs.windows and "nul" or "/dev/null"

function M.powershell()
    -- Clear PSModulePath first: when the tests run from PowerShell 7 (as in CI),
    -- Windows PowerShell 5.1 inherits pwsh's module folders and can't load
    -- built-in cmdlets like Get-FileHash. Unset, 5.1 uses its own defaults.
    if fs.windows then return 'set "PSModulePath=" && powershell -NoProfile -ExecutionPolicy Bypass' end
    if fs.run("command -v pwsh >/dev/null 2>&1") then return "pwsh -NoProfile" end
    return nil
end

local PS = M.powershell()
M.PS = PS

-- Runs a PowerShell command string; .NET only, so it works when CI's pwsh 7
-- module path leaks into Windows PowerShell 5.1.
function M.ps(command)
    return fs.run(PS .. ' -Command "$ErrorActionPreference = \'Stop\'; ' .. command .. '" >' .. M.NULL .. ' 2>&1')
end

function M.zip_dir(src, zip)
    assert(M.ps("Add-Type -AssemblyName System.IO.Compression.FileSystem; "
        .. "[IO.Compression.ZipFile]::CreateFromDirectory('" .. src .. "', '" .. zip .. "')"), "zipping failed")
end

function M.unzip(zip, dest)
    assert(M.ps("Add-Type -AssemblyName System.IO.Compression.FileSystem; "
        .. "[IO.Compression.ZipFile]::ExtractToDirectory('" .. zip .. "', '" .. dest .. "')"), "extracting failed")
end

function M.sha256(path)
    local out = fs.capture(PS .. ' -Command "(Get-FileHash -LiteralPath \'' .. path .. '\' -Algorithm SHA256).Hash"')
    return (out:gsub("%s+", ""))
end

-- Sorted relative paths (forward slashes) of every file under dir.
function M.list_files(dir)
    local list = {}
    local cmd = fs.windows and ('dir /s /b /a:-d "' .. dir .. '" 2>nul') or ('find "' .. dir .. '" -type f')
    for line in fs.capture(cmd):gmatch("[^\r\n]+") do
        list[#list + 1] = (line:sub(#dir + 2):gsub("\\", "/"))
    end
    table.sort(list)
    return list
end

M.ROADIE_FILES = {
    "ue4ss/Mods/Roadie/LICENSE.txt",
    "ue4ss/Mods/Roadie/Scripts/main.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/app.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/chart.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/config.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/dirs.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/gamedirs.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/hooks.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/ini.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/log.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/midchart.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/midi.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/notes.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/settings.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/settings_menu.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/songs.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/text.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/timing.lua",
    "ue4ss/Mods/Roadie/Scripts/roadie/version.lua",
    "ue4ss/Mods/Roadie/Songs/README.txt",
    "ue4ss/Mods/Roadie/enabled.txt",
}

-- A stand-in for the UE4SS release zip with the same layout.
M.FAKE_UE4SS = {
    ["dwmapi.dll"] = "fake proxy dll",
    ["ue4ss/UE4SS.dll"] = "fake ue4ss dll",
    ["ue4ss/LICENSE"] = "MIT License (UE4SS)",
    ["ue4ss/UE4SS-settings.ini"] = "[General]\n",
    ["ue4ss/Mods/mods.txt"] = "Keybinds : 1\n",
    ["ue4ss/Mods/shared/UEHelpers/UEHelpers.lua"] = "return {}\n",
}

function M.native(rel) return (rel:gsub("/", fs.sep)) end

-- Builds the fake UE4SS zip in dir; returns its path and SHA-256.
function M.make_fake_ue4ss(dir, skip)
    local src = fs.join(dir, "fake-ue4ss")
    for rel, content in pairs(M.FAKE_UE4SS) do
        if rel ~= skip then fs.write(fs.join(src, M.native(rel)), content) end
    end
    local zip = fs.join(dir, "fake-ue4ss.zip")
    M.zip_dir(src, zip)
    return zip, M.sha256(zip)
end

function M.sorted_union(a, b)
    local out = {}
    for _, v in ipairs(a) do out[#out + 1] = v end
    for _, v in ipairs(b) do out[#out + 1] = v end
    table.sort(out)
    return out
end

function M.fake_ue4ss_files()
    local list = {}
    for rel in pairs(M.FAKE_UE4SS) do list[#list + 1] = rel end
    table.sort(list)
    return list
end

return M
