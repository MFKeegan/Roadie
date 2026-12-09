-- End-to-end through the release pipeline: build the zip with
-- scripts/package.ps1, extract it into a fake game install the way a player
-- would, and boot it. Needs PowerShell (Windows) or pwsh (Linux/macOS).

local fs = require("lib.fs")
local Host = require("lib.fake_ue4ss")

local function powershell()
    if fs.windows then return "powershell -NoProfile -ExecutionPolicy Bypass" end
    if fs.run("command -v pwsh >/dev/null 2>&1") then return "pwsh -NoProfile" end
    return nil
end

local PS = powershell()
local VERSION = "9.9.9-e2e"

if not PS then
    describe("e2e: release zip", function() pending("PowerShell not available; skipping package tests") end)
    return
end

describe("e2e: release zip", function()
    local out, extracted, zip

    local function build_and_extract()
        out = fs.tmpdir("roadie-dist")
        extracted = fs.join(out, "x")
        zip = fs.join(out, "Roadie-" .. VERSION .. ".zip")
        local ok = fs.run(PS .. ' -File scripts/package.ps1 -Version ' .. VERSION .. ' -OutDir "' .. out .. '"' .. (fs.windows and " >nul" or " >/dev/null"))
        assert(ok, "package.ps1 failed")
        assert(fs.read(zip), "zip not created at " .. zip)
        -- .NET ZipFile rather than Expand-Archive: when CI runs this from pwsh 7,
        -- Windows PowerShell 5.1 inherits PSModulePath and loads pwsh's
        -- incompatible Archive module, and Expand-Archive fails.
        local ex = PS .. ' -Command "$ErrorActionPreference = \'Stop\'; '
            .. 'Add-Type -AssemblyName System.IO.Compression.FileSystem; '
            .. '[IO.Compression.ZipFile]::ExtractToDirectory(\'' .. zip .. '\', \'' .. extracted .. '\')"'
        assert(fs.run(ex), "extracting the zip failed")
        assert(fs.read(fs.join(extracted, "ue4ss", "Mods", "Roadie", "Scripts", "main.lua")), "zip extracted but main.lua is missing")
    end

    before_all(build_and_extract)
    after_all(function() fs.rmrf(out) end)

    local function entries()
        local list = {}
        local cmd = fs.windows and ('dir /s /b /a:-d "' .. extracted .. '"') or ('find "' .. extracted .. '" -type f')
        for line in fs.capture(cmd):gmatch("[^\r\n]+") do
            list[#list + 1] = line:sub(#extracted + 2):gsub("\\", "/")
        end
        table.sort(list)
        return list
    end

    it("contains exactly the files a player needs", function()
        expect(entries()).to_equal({
            "ue4ss/Mods/Roadie/LICENSE.txt",
            "ue4ss/Mods/Roadie/Scripts/main.lua",
            "ue4ss/Mods/Roadie/Scripts/roadie/config.lua",
            "ue4ss/Mods/Roadie/Scripts/roadie/gamedirs.lua",
            "ue4ss/Mods/Roadie/Scripts/roadie/hooks.lua",
            "ue4ss/Mods/Roadie/Scripts/roadie/ini.lua",
            "ue4ss/Mods/Roadie/Scripts/roadie/log.lua",
            "ue4ss/Mods/Roadie/Scripts/roadie/songs.lua",
            "ue4ss/Mods/Roadie/Scripts/roadie/version.lua",
            "ue4ss/Mods/Roadie/Songs/README.txt",
            "ue4ss/Mods/Roadie/enabled.txt",
        })
    end)

    it("uses forward slashes in zip entry names", function()
        local f = assert(io.open(zip, "rb"))
        local bytes = f:read("a")
        f:close()
        expect(bytes).to_contain("ue4ss/Mods/Roadie/Scripts/main.lua")
        expect(bytes).not_to_contain("ue4ss\\Mods")
    end)

    it("stamps the version into the packaged mod", function()
        expect(fs.read(fs.join(extracted, "ue4ss", "Mods", "Roadie", "Scripts", "roadie", "version.lua"))).to_match('^return "9%.9%.9%-e2e"%s*$')
    end)

    it("does not change version.lua in the repo", function()
        expect(fs.read("mod/Roadie/Scripts/roadie/version.lua")).to_contain('"0.0.0-dev"')
    end)

    it("boots from the extracted zip and finds a song", function()
        local host = Host.new()
        local ok, err = pcall(function()
            host:install_mod_from(fs.join(extracted, "ue4ss", "Mods", "Roadie"), "Roadie")
            host:install_globals()
            host:add_song("Zip Test")
            expect(host:load_mod("Roadie")).to_be(true)
            expect(host:errors()).to_equal({})
            expect(host:log_text()).to_contain("Roadie " .. VERSION .. " loading")
            expect(host:log_text()).to_contain("Found 1 custom song(s)")
        end)
        host:destroy()
        if not ok then error(err, 0) end
    end)
end)
