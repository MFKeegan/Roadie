-- End-to-end tests for the Windows installer (installer/Roadie.iss).
-- Builds a test installer once (fake UE4SS, separate AppId, no Add/Remove
-- Programs entry), then runs silent installs into fake game folders.
-- Windows only; needs Inno Setup 6 (winget install JRSoftware.InnoSetup).

local fs = require("lib.fs")
local R = require("lib.release")
local Host = require("lib.fake_ue4ss")

local VERSION = "9.9.9-e2e"

local function find_iscc()
    if not fs.windows then return nil end
    local candidates = {
        (os.getenv("LOCALAPPDATA") or "") .. "\\Programs\\Inno Setup 6\\ISCC.exe",
        (os.getenv("ProgramFiles(x86)") or "") .. "\\Inno Setup 6\\ISCC.exe",
        (os.getenv("ProgramFiles") or "") .. "\\Inno Setup 6\\ISCC.exe",
    }
    for _, p in ipairs(candidates) do if fs.read(p) then return p end end
    if fs.run("where ISCC.exe >nul 2>&1") then return "ISCC.exe" end
    return nil
end

if not find_iscc() then
    describe("e2e: installer", function() pending("Windows with Inno Setup 6 needed; skipping installer tests") end)
    return
end

-- Runs a GUI exe and waits for it (and the processes it starts, which Inno's
-- installer and uninstaller both do); true if it exited with 0.
-- cmd's `start /wait` doesn't pass the exit code back reliably, so this goes
-- through a small PowerShell script.
local TIMEOUT = 120
local runner_count = 0
local function run_and_wait(exe, args)
    runner_count = runner_count + 1
    local base = fs.join(os.getenv("TEMP"), string.format("roadie-run-%d-%d", os.time(), runner_count))
    local script, log = base .. ".ps1", base .. ".log"
    fs.write(script, table.concat({
        "$j = Start-Job { param($e, $a) (Start-Process -FilePath $e -ArgumentList $a -Wait -PassThru).ExitCode }"
            .. " -ArgumentList '" .. exe .. "', '" .. args .. ' /LOG="' .. log .. '"' .. "'",
        "if (Wait-Job $j -Timeout " .. TIMEOUT .. ") { exit [int](Receive-Job $j) }",
        -- Setup.exe runs is-*.tmp\\<name>.tmp; the uninstaller runs a copy of itself from TEMP.
        "Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and ($_.ExecutablePath -eq '" .. exe
            .. "' -or $_.ExecutablePath -like '*\\is-*.tmp\\*' -or $_.Name -like '_iu*.tmp') } |"
            .. " ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }",
        "exit 124",
    }, "\r\n") .. "\r\n")
    local ok, _, code = os.execute(R.PS .. ' -File "' .. script .. '" >nul 2>&1')
    fs.remove(script)
    local log_text = fs.read(log) or "(no Inno log written)"
    fs.remove(log)
    if code == 124 then
        error(string.format("%s timed out after %ds (hidden dialog?). End of Inno log:\n%s",
            exe, TIMEOUT, log_text:sub(-3000)), 2)
    end
    return ok == true and code == 0
end

local SILENT = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART"

describe("e2e: installer", function()
    local out, setup, empty_dir, missing_dir

    before_all(function()
        out = fs.tmpdir("roadie-installer")
        local fake, hash = R.make_fake_ue4ss(out)
        local ok = fs.run(R.PS .. ' -File scripts/build-installer.ps1 -Version ' .. VERSION .. ' -OutDir "' .. fs.join(out, "dist")
            .. '" -Ue4ssZip "' .. fake .. '" -Ue4ssSha256 ' .. hash .. ' -TestBuild >nul 2>&1')
        assert(ok, "build-installer.ps1 failed")
        setup = fs.join(out, "dist", "Roadie-Setup-" .. VERSION .. ".exe")
        assert(fs.read(setup), "installer not created")
        -- Keep detection away from this machine's real Steam/Epic installs.
        empty_dir = fs.join(out, "empty")
        fs.mkdir(empty_dir)
        missing_dir = fs.join(out, "does-not-exist")
    end)
    after_all(function() fs.rmrf(out) end)

    local hosts = {}
    local function new_game()
        local host = Host.new()
        hosts[#hosts + 1] = host
        return host
    end
    after_each(function()
        for _, h in ipairs(hosts) do h:destroy() end
        hosts = {}
    end)

    local function isolated(extra)
        return ' /STEAMPATH="' .. missing_dir .. '" /EPICMANIFESTS="' .. empty_dir .. '"' .. (extra or "")
    end

    local function install(dir, extra)
        return run_and_wait(setup, SILENT .. ' /DIR="' .. dir .. '"' .. isolated(extra))
    end

    local function uninstall(dir)
        local exe = fs.join(dir, "ue4ss", "Mods", "Roadie", "uninstall", "unins000.exe")
        assert(fs.read(exe), "uninstaller missing")
        local ok = run_and_wait(exe, SILENT)
        -- the uninstaller can finish removing files a moment after exiting
        local main = fs.join(dir, "ue4ss", "Mods", "Roadie", "Scripts", "main.lua")
        for _ = 1, 10 do
            if not fs.read(main) then break end
            fs.run("ping -n 2 127.0.0.1 >nul")
        end
        return ok
    end

    local function file(dir, rel) return fs.read(fs.join(dir, R.native(rel))) end

    local function roadie_installed(dir)
        for _, rel in ipairs(R.ROADIE_FILES) do
            if not file(dir, rel) then return false, rel end
        end
        return true
    end

    describe("fresh install", function()
        it("installs UE4SS and Roadie into the game's Win64 folder", function()
            local host = new_game()
            expect(install(host.win64)).to_be(true)
            local ok, missing = roadie_installed(host.win64)
            expect(ok and true or missing).to_be(true)
            for rel, content in pairs(R.FAKE_UE4SS) do expect(file(host.win64, rel)).to_be(content) end
            expect(file(host.win64, "ue4ss/Mods/Roadie/Scripts/roadie/version.lua")).to_contain(VERSION)
        end)

        it("boots in the simulated UE4SS and finds a song", function()
            local host = new_game()
            expect(install(host.win64)).to_be(true)
            host:install_globals()
            host:add_song("Installed Song")
            expect(host:load_mod("Roadie")).to_be(true)
            expect(host:errors()).to_equal({})
            expect(host:log_text()).to_contain("Roadie " .. VERSION .. " loading")
            expect(host:log_text()).to_contain("Found 1 custom song(s)")
        end)
    end)

    describe("existing UE4SS", function()
        local function with_user_ue4ss(host)
            fs.write(fs.join(host.win64, "dwmapi.dll"), "user's dwmapi")
            fs.write(fs.join(host.win64, "ue4ss", "UE4SS.dll"), "user's ue4ss")
            fs.write(fs.join(host.win64, "ue4ss", "Mods", "mods.txt"), "OtherMod : 1\n")
            fs.write(fs.join(host.win64, "ue4ss", "UE4SS-settings.ini"), "user settings")
        end

        it("is left untouched and Roadie is added", function()
            local host = new_game()
            with_user_ue4ss(host)
            expect(install(host.win64)).to_be(true)
            expect(file(host.win64, "dwmapi.dll")).to_be("user's dwmapi")
            expect(file(host.win64, "ue4ss/UE4SS.dll")).to_be("user's ue4ss")
            expect(file(host.win64, "ue4ss/Mods/mods.txt")).to_be("OtherMod : 1\n")
            expect(file(host.win64, "ue4ss/UE4SS-settings.ini")).to_be("user settings")
            expect(file(host.win64, "ue4ss/LICENSE")).to_be_nil()
            expect((roadie_installed(host.win64))).to_be(true)
        end)

        it("survives uninstalling Roadie", function()
            local host = new_game()
            with_user_ue4ss(host)
            expect(install(host.win64)).to_be(true)
            expect(uninstall(host.win64)).to_be(true)
            expect(file(host.win64, "dwmapi.dll")).to_be("user's dwmapi")
            expect(file(host.win64, "ue4ss/UE4SS.dll")).to_be("user's ue4ss")
            expect(file(host.win64, "ue4ss/Mods/Roadie/Scripts/main.lua")).to_be_nil()
        end)
    end)

    describe("refuses to install", function()
        it("when the folder isn't the game's Win64 folder", function()
            local dir = fs.join(out, "not-a-game")
            fs.mkdir(dir)
            expect(install(dir)).to_be(false)
            expect(file(dir, "dwmapi.dll")).to_be_nil()
            expect(file(dir, "ue4ss/Mods/Roadie/Scripts/main.lua")).to_be_nil()
            fs.rmrf(dir)
        end)

        it("over another tool's dwmapi.dll", function()
            local host = new_game()
            fs.write(fs.join(host.win64, "dwmapi.dll"), "someone else's")
            expect(install(host.win64)).to_be(false)
            expect(file(host.win64, "dwmapi.dll")).to_be("someone else's")
            expect(file(host.win64, "ue4ss/Mods/Roadie/Scripts/main.lua")).to_be_nil()
        end)
    end)

    describe("upgrade", function()
        it("keeps config.lua edits, settings.ini and songs", function()
            local host = new_game()
            expect(install(host.win64)).to_be(true)
            local config = fs.join(host.win64, "ue4ss", "Mods", "Roadie", "Scripts", "roadie", "config.lua")
            fs.write(config, "return { rescan_key = 'F9', debug = true }")
            local settings = fs.join(host.win64, "ue4ss", "Mods", "Roadie", "settings.ini")
            fs.write(settings, "[folders]\n1 = D:\\My Songs\n")
            host:add_song("Kept Song")
            expect(install(host.win64)).to_be(true)
            expect(fs.read(config)).to_be("return { rescan_key = 'F9', debug = true }")
            expect(fs.read(settings)).to_be("[folders]\n1 = D:\\My Songs\n")
            expect(file(host.win64, "ue4ss/Mods/Roadie/Songs/Kept Song/song.ini")).to_be_truthy()
            expect(file(host.win64, "ue4ss/Mods/Roadie/Scripts/main.lua")).to_be_truthy()
        end)

        it("restores deleted Roadie files", function()
            local host = new_game()
            expect(install(host.win64)).to_be(true)
            fs.remove(fs.join(host.win64, "ue4ss", "Mods", "Roadie", "Scripts", "roadie", "songs.lua"))
            expect(install(host.win64)).to_be(true)
            expect(file(host.win64, "ue4ss/Mods/Roadie/Scripts/roadie/songs.lua")).to_be_truthy()
        end)
    end)

    describe("uninstall", function()
        it("removes Roadie and the UE4SS it installed, but keeps songs and settings.ini", function()
            local host = new_game()
            expect(install(host.win64)).to_be(true)
            host:add_song("Precious Song")
            fs.write(fs.join(host.win64, "ue4ss", "Mods", "Roadie", "settings.ini"), "[folders]\n1 = D:\\My Songs\n")
            expect(uninstall(host.win64)).to_be(true)
            expect(file(host.win64, "ue4ss/Mods/Roadie/Scripts/main.lua")).to_be_nil()
            expect(file(host.win64, "dwmapi.dll")).to_be_nil()
            expect(file(host.win64, "ue4ss/UE4SS.dll")).to_be_nil()
            expect(file(host.win64, "ue4ss/Mods/Roadie/Songs/Precious Song/song.ini")).to_be_truthy()
            expect(file(host.win64, "ue4ss/Mods/Roadie/settings.ini")).to_be("[folders]\n1 = D:\\My Songs\n")
            expect(file(host.win64, host.win64:match("[^\\]+$") and "StageTour-Win64-Shipping.exe")).to_be_truthy()
        end)
    end)

    describe("finding the game", function()
        local function fake_game_at(root)
            local win64 = fs.join(root, "StageTour", "Binaries", "Win64")
            fs.write(fs.join(win64, "StageTour-Win64-Shipping.exe"), "")
            fs.write(fs.join(root, "Engine", "Binaries", "Win64", "CrashReportClient.exe"), "")
            return win64
        end

        it("finds a Steam install in a secondary library", function()
            local steam = fs.join(out, "steam-a", "Steam")
            local lib = fs.join(out, "steam-a", "Library 2")
            fs.write(fs.join(steam, "steamapps", "libraryfolders.vdf"),
                '"libraryfolders"\n{\n\t"0"\n\t{\n\t\t"path"\t\t"' .. steam:gsub("\\", "\\\\") .. '"\n\t}\n'
                .. '\t"1"\n\t{\n\t\t"path"\t\t"' .. lib:gsub("\\", "\\\\") .. '"\n\t}\n}\n')
            fs.write(fs.join(lib, "steamapps", "appmanifest_4452700.acf"),
                '"AppState"\n{\n\t"appid"\t\t"4452700"\n\t"installdir"\t\t"STAGE TOUR"\n}\n')
            local win64 = fake_game_at(fs.join(lib, "steamapps", "common", "STAGE TOUR"))
            local ok = run_and_wait(setup, SILENT .. ' /STEAMPATH="' .. steam .. '" /EPICMANIFESTS="' .. empty_dir .. '"')
            expect(ok).to_be(true)
            expect(file(win64, "ue4ss/Mods/Roadie/Scripts/main.lua")).to_be_truthy()
            expect(uninstall(win64)).to_be(true)
        end)

        it("finds a Steam install in the main Steam folder", function()
            local steam = fs.join(out, "steam-b", "Steam")
            fs.write(fs.join(steam, "steamapps", "appmanifest_4452700.acf"), '"AppState"\n{\n\t"installdir"\t\t"STAGE TOUR"\n}\n')
            local win64 = fake_game_at(fs.join(steam, "steamapps", "common", "STAGE TOUR"))
            expect(run_and_wait(setup, SILENT .. ' /STEAMPATH="' .. steam .. '" /EPICMANIFESTS="' .. empty_dir .. '"')).to_be(true)
            expect(file(win64, "ue4ss/Mods/Roadie/Scripts/main.lua")).to_be_truthy()
            expect(uninstall(win64)).to_be(true)
        end)

        it("finds an Epic install", function()
            local manifests = fs.join(out, "epic", "Manifests")
            local root = fs.join(out, "epic", "Games", "StageTour")
            fs.write(fs.join(manifests, "ABC123.item"),
                '{\n\t"FormatVersion": 0,\n\t"DisplayName": "STAGE TOUR",\n\t"InstallLocation": "'
                .. root:gsub("\\", "\\\\") .. '",\n\t"AppName": "x"\n}\n')
            fs.write(fs.join(manifests, "Other.item"), '{\n\t"DisplayName": "Some Other Game",\n\t"InstallLocation": "C:\\\\Nope"\n}\n')
            local win64 = fake_game_at(root)
            expect(run_and_wait(setup, SILENT .. ' /STEAMPATH="' .. missing_dir .. '" /EPICMANIFESTS="' .. manifests .. '"')).to_be(true)
            expect(file(win64, "ue4ss/Mods/Roadie/Scripts/main.lua")).to_be_truthy()
            expect(uninstall(win64)).to_be(true)
        end)

        it("fails cleanly in silent mode when the game can't be found", function()
            expect(run_and_wait(setup, SILENT .. isolated())).to_be(false)
        end)
    end)
end)
