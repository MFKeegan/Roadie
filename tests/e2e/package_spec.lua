-- End-to-end through the release pipeline: build both zips with
-- scripts/package.ps1, extract them the way a player would, and boot them.
-- Needs PowerShell (Windows) or pwsh (Linux/macOS).
--
-- A small fake UE4SS zip stands in for the real one so these tests run
-- offline. Set ROADIE_NETWORK_TESTS=1 to also build with the real UE4SS
-- download (CI does).

local fs = require("lib.fs")
local Host = require("lib.fake_ue4ss")

local R = require("lib.release")
local PS = R.PS
local VERSION = "9.9.9-e2e"
local NULL = R.NULL

if not PS then
    describe("e2e: release zips", function() pending("PowerShell not available; skipping package tests") end)
    return
end

local unzip, list_files, make_fake_ue4ss, sorted_union = R.unzip, R.list_files, R.make_fake_ue4ss, R.sorted_union
local ROADIE_FILES, FAKE_UE4SS = R.ROADIE_FILES, R.FAKE_UE4SS

local function package(out, extra)
    return fs.run(PS .. ' -File scripts/package.ps1 -Version ' .. VERSION .. ' -OutDir "' .. out .. '" ' .. (extra or "") .. ' >' .. NULL .. ' 2>&1')
end

local function boot_from(extracted)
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
end

describe("e2e: release zips", function()
    local out, full_zip, mod_zip, full_dir, mod_dir

    before_all(function()
        out = fs.tmpdir("roadie-dist")
        local fake, hash = make_fake_ue4ss(out)
        assert(package(fs.join(out, "dist"), '-Ue4ssZip "' .. fake .. '" -Ue4ssSha256 ' .. hash), "package.ps1 failed")
        full_zip = fs.join(out, "dist", "Roadie-" .. VERSION .. ".zip")
        mod_zip = fs.join(out, "dist", "Roadie-" .. VERSION .. "-mod-only.zip")
        assert(fs.read(full_zip), "full zip not created")
        assert(fs.read(mod_zip), "mod-only zip not created")
        full_dir, mod_dir = fs.join(out, "full"), fs.join(out, "mod")
        unzip(full_zip, full_dir)
        unzip(mod_zip, mod_dir)
    end)
    after_all(function() fs.rmrf(out) end)

    describe("mod-only zip", function()
        it("contains exactly the Roadie files", function()
            expect(list_files(mod_dir)).to_equal(ROADIE_FILES)
        end)

        it("does not include UE4SS", function()
            expect(fs.read(fs.join(mod_dir, "dwmapi.dll"))).to_be_nil()
        end)

        it("boots and finds a song", function() boot_from(mod_dir) end)
    end)

    describe("full zip", function()
        it("contains UE4SS plus the Roadie files, nothing else", function()
            expect(list_files(full_dir)).to_equal(sorted_union(R.fake_ue4ss_files(), ROADIE_FILES))
        end)

        it("ships UE4SS files byte-for-byte, including its license", function()
            for rel, content in pairs(FAKE_UE4SS) do
                expect(fs.read(fs.join(full_dir, (rel:gsub("/", fs.sep))))).to_be(content)
            end
        end)

        it("contains the same Roadie files as the mod-only zip", function()
            for _, rel in ipairs(ROADIE_FILES) do
                local p = rel:gsub("/", fs.sep)
                expect(fs.read(fs.join(full_dir, p))).to_be(fs.read(fs.join(mod_dir, p)))
            end
        end)

        it("boots and finds a song", function() boot_from(full_dir) end)
    end)

    describe("both zips", function()
        it("use forward slashes in entry names", function()
            for _, zip in ipairs({ full_zip, mod_zip }) do
                local bytes = fs.read(zip)
                expect(bytes).to_contain("ue4ss/Mods/Roadie/Scripts/main.lua")
                expect(bytes).not_to_contain("ue4ss\\Mods")
            end
        end)

        it("have the version stamped in", function()
            for _, dir in ipairs({ full_dir, mod_dir }) do
                expect(fs.read(fs.join(dir, "ue4ss", "Mods", "Roadie", "Scripts", "roadie", "version.lua")))
                    .to_match('^return "9%.9%.9%-e2e"%s*$')
            end
        end)

        it("leave version.lua in the repo unchanged", function()
            expect(fs.read("mod/Roadie/Scripts/roadie/version.lua")).to_contain('"0.0.0-dev"')
        end)
    end)
end)

describe("e2e: release build refuses bad UE4SS input", function()
    local out
    before_each(function() out = fs.tmpdir("roadie-bad") end)
    after_each(function() fs.rmrf(out) end)

    local function built_any()
        return fs.read(fs.join(out, "dist", "Roadie-" .. VERSION .. ".zip")) ~= nil
            or fs.read(fs.join(out, "dist", "Roadie-" .. VERSION .. "-mod-only.zip")) ~= nil
    end

    it("fails on a checksum mismatch and builds nothing", function()
        local fake = make_fake_ue4ss(out)
        local wrong = string.rep("0", 64)
        expect(package(fs.join(out, "dist"), '-Ue4ssZip "' .. fake .. '" -Ue4ssSha256 ' .. wrong)).to_be(false)
        expect(built_any()).to_be(false)
    end)

    it("fails when the UE4SS zip has no dwmapi.dll", function()
        local fake, hash = make_fake_ue4ss(out, "dwmapi.dll")
        expect(package(fs.join(out, "dist"), '-Ue4ssZip "' .. fake .. '" -Ue4ssSha256 ' .. hash)).to_be(false)
        expect(fs.read(fs.join(out, "dist", "Roadie-" .. VERSION .. ".zip"))).to_be_nil()
    end)

    it("fails when a local UE4SS zip is used without its checksum (pinned hash won't match)", function()
        local fake = make_fake_ue4ss(out)
        expect(package(fs.join(out, "dist"), '-Ue4ssZip "' .. fake .. '"')).to_be(false)
        expect(built_any()).to_be(false)
    end)
end)

if os.getenv("ROADIE_NETWORK_TESTS") == "1" then
    describe("e2e: release with the real UE4SS download", function()
        local out
        before_all(function() out = fs.tmpdir("roadie-real") end)
        after_all(function() fs.rmrf(out) end)

        it("downloads the pinned UE4SS, verifies it and builds a bootable full zip", function()
            assert(package(fs.join(out, "dist")), "package.ps1 failed")
            local dir = fs.join(out, "full")
            unzip(fs.join(out, "dist", "Roadie-" .. VERSION .. ".zip"), dir)
            local files = list_files(dir)
            expect(files).to_contain("dwmapi.dll")
            expect(files).to_contain("ue4ss/UE4SS.dll")
            expect(files).to_contain("ue4ss/LICENSE")
            expect(files).to_contain("ue4ss/Mods/Roadie/Scripts/main.lua")
            boot_from(dir)
        end)
    end)
end
