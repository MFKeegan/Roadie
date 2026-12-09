local fs = require("lib.fs")

describe("settings.normalize_path", function()
    local settings
    before_each(function() settings = require("roadie.settings") end)

    local good = {
        { "D:\\Songs", "D:\\Songs" },
        { "  D:\\Songs  ", "D:\\Songs" },
        { '"D:\\Clone Hero\\Songs"', "D:\\Clone Hero\\Songs" },
        { '" D:\\Songs "', "D:\\Songs" },
        { "D:/Clone Hero/Songs/", "D:\\Clone Hero\\Songs" },
        { "D:\\Songs\\\\Pack\\", "D:\\Songs\\Pack" },
        { "d:\\songs", "D:\\songs" },
        { "D:\\", "D:\\" },
        { "D:", "D:\\" },
        { "D:/", "D:\\" },
        { "\\\\nas\\music\\Songs\\", "\\\\nas\\music\\Songs" },
        { "//nas/music", "\\\\nas\\music" },
        { "D:\\Mötley Crüe 曲", "D:\\Mötley Crüe 曲" },
        -- Regression: found by the fuzzer (seed 142542). Normalizing twice gave a different path.
        { "D:\\Songs \\ ", "D:\\Songs" },
        { "D:\\ \\", "D:\\" },
    }
    for _, g in ipairs(good) do
        it("turns " .. g[1] .. " into " .. g[2], function()
            expect(settings.normalize_path(g[1])).to_be(g[2])
        end)
    end

    local bad = {
        { "", "path is empty" },
        { "   ", "path is empty" },
        { '""', "path is empty" },
        { "Songs", "use a full path" },
        { "\\Songs", "use a full path" },
        { "..\\Songs", "use a full path" },
        { "\\\\nas", "use a full path" },
        { "D:\\Songs?", "characters Windows doesn't allow" },
        { "D:\\a|b", "characters Windows doesn't allow" },
        { "D:\\a\"b", "characters Windows doesn't allow" },
        { "D:\\a\nb", "characters Windows doesn't allow" },
        { "D:\\a:b", "characters Windows doesn't allow" },
    }
    for _, b in ipairs(bad) do
        it("rejects " .. string.format("%q", b[1]), function()
            local p, err = settings.normalize_path(b[1])
            expect(p).to_be_nil()
            expect(err).to_contain(b[2])
        end)
    end

    it("rejects a non-string", function()
        local p, err = settings.normalize_path(42)
        expect(p).to_be_nil()
        expect(err).to_be("path must be text")
    end)
end)

describe("settings.contains", function()
    local settings
    before_each(function() settings = require("roadie.settings") end)

    it("is true for the same folder, ignoring case", function()
        expect(settings.contains("D:\\Songs", "d:\\SONGS")).to_be(true)
    end)

    it("is true for a folder inside", function()
        expect(settings.contains("D:\\Songs", "D:\\Songs\\Pack")).to_be(true)
        expect(settings.contains("D:\\", "D:\\Songs")).to_be(true)
    end)

    it("is false for a sibling that shares a prefix", function()
        expect(settings.contains("D:\\Songs", "D:\\Songs2")).to_be(false)
    end)

    it("is false for the outer folder", function()
        expect(settings.contains("D:\\Songs\\Pack", "D:\\Songs")).to_be(false)
    end)
end)

describe("settings folders", function()
    local settings, s
    before_each(function()
        settings = require("roadie.settings")
        s = settings.new()
    end)

    it("adds folders with increasing ids", function()
        expect(settings.add_folder(s, "D:\\A")).to_equal({ id = 1, path = "D:\\A" })
        expect(settings.add_folder(s, "D:\\B").id).to_be(2)
        expect(s.folders).to_equal({ { id = 1, path = "D:\\A" }, { id = 2, path = "D:\\B" } })
    end)

    it("never reuses the id of a removed folder still above the others", function()
        settings.add_folder(s, "D:\\A")
        settings.add_folder(s, "D:\\B")
        settings.remove_folder(s, 1)
        expect(settings.add_folder(s, "D:\\C").id).to_be(3)
    end)

    it("rejects a bad path when adding", function()
        local f, err = settings.add_folder(s, "Songs")
        expect(f).to_be_nil()
        expect(err).to_contain("full path")
        expect(s.folders).to_equal({})
    end)

    it("rejects the same folder twice, ignoring case and slashes", function()
        settings.add_folder(s, "D:\\Songs")
        local f, err = settings.add_folder(s, '"d:/songs/"')
        expect(f).to_be_nil()
        expect(err).to_be("that folder is already added")
    end)

    it("rejects a folder inside or around one already added", function()
        settings.add_folder(s, "D:\\Songs")
        expect(select(2, settings.add_folder(s, "D:\\Songs\\Pack"))).to_be("that folder is inside D:\\Songs, which is already added")
        expect(select(2, settings.add_folder(s, "D:\\"))).to_be("that folder contains D:\\Songs, which is already added")
    end)

    it("rejects a folder overlapping the reserved Songs folder", function()
        local reserved = "C:\\Game\\Mods\\Roadie\\Songs"
        expect(select(2, settings.add_folder(s, reserved, reserved))).to_contain("Roadie's own Songs folder")
        expect(select(2, settings.add_folder(s, reserved .. "\\Pack", reserved))).to_contain("Roadie's own Songs folder")
        expect(select(2, settings.add_folder(s, "C:\\Game", reserved))).to_contain("Roadie's own Songs folder")
        expect(settings.add_folder(s, "D:\\Songs", reserved).id).to_be(1)
    end)

    it("edits a folder's path and keeps its id", function()
        settings.add_folder(s, "D:\\A")
        expect(settings.edit_folder(s, 1, "E:\\A")).to_equal({ id = 1, path = "E:\\A" })
        expect(s.folders).to_equal({ { id = 1, path = "E:\\A" } })
    end)

    it("lets a folder be edited to its own path written differently", function()
        settings.add_folder(s, "D:\\A")
        expect(settings.edit_folder(s, 1, "d:\\A\\").path).to_be("D:\\A")
    end)

    it("rejects edits that clash, are invalid or name no folder", function()
        settings.add_folder(s, "D:\\A")
        settings.add_folder(s, "D:\\B")
        expect(select(2, settings.edit_folder(s, 2, "D:\\A"))).to_be("that folder is already added")
        expect(select(2, settings.edit_folder(s, 2, "B"))).to_contain("full path")
        expect(select(2, settings.edit_folder(s, 9, "D:\\C"))).to_be("no song folder with id 9")
        expect(s.folders[2].path).to_be("D:\\B")
    end)

    it("removes a folder and returns it", function()
        settings.add_folder(s, "D:\\A")
        expect(settings.remove_folder(s, 1)).to_equal({ id = 1, path = "D:\\A" })
        expect(s.folders).to_equal({})
        expect(select(2, settings.remove_folder(s, 1))).to_be("no song folder with id 1")
    end)

    it("finds a folder by id", function()
        settings.add_folder(s, "D:\\A")
        expect(settings.find_folder(s, 1).path).to_be("D:\\A")
        expect(settings.find_folder(s, 2)).to_be_nil()
    end)

    it("copies settings without sharing folder tables", function()
        settings.add_folder(s, "D:\\A")
        local c = settings.copy(s)
        c.folders[1].path = "changed"
        expect(s.folders[1].path).to_be("D:\\A")
    end)
end)

describe("settings.parse and serialize", function()
    local settings
    before_each(function() settings = require("roadie.settings") end)

    it("reads folders in id order", function()
        local s, problems = settings.parse("[folders]\n2 = E:\\B\n1 = D:\\A\n")
        expect(s.folders).to_equal({ { id = 1, path = "D:\\A" }, { id = 2, path = "E:\\B" } })
        expect(problems).to_equal({})
    end)

    it("returns empty settings for empty or unrelated text", function()
        expect(settings.parse("").folders).to_equal({})
        expect(settings.parse(nil).folders).to_equal({})
        expect(settings.parse("folders = 1\n[other]\nx = 1\n").folders).to_equal({})
    end)

    it("skips bad lines and keeps the rest, describing each problem", function()
        local s, problems = settings.parse(table.concat({
            "[folders]", "1 = D:\\A", "two = D:\\B", "0 = D:\\C", "1.5 = D:\\D", "3 = relative", "4 = d:\\a", "5 = D:\\E",
        }, "\n"))
        expect(s.folders).to_equal({ { id = 1, path = "D:\\A" }, { id = 5, path = "D:\\E" } })
        expect(problems).to_equal({
            "[folders] '0' is not a folder id (use 1, 2, 3, ...)",
            "[folders] '1.5' is not a folder id (use 1, 2, 3, ...)",
            "[folders] 'two' is not a folder id (use 1, 2, 3, ...)",
            "[folders] 3 = relative: use a full path, like D:\\Songs",
            "[folders] 4 = d:\\a: that folder is already added",
        })
    end)

    it("cleans up hand-typed paths", function()
        expect(settings.parse('[Folders]\n1 = "D:/Clone Hero/Songs/"\n').folders[1].path).to_be("D:\\Clone Hero\\Songs")
    end)

    it("round-trips through serialize", function()
        local s = settings.new()
        settings.add_folder(s, "D:\\Clone Hero\\Songs")
        settings.add_folder(s, "\\\\nas\\music")
        settings.add_folder(s, "E:\\Ünïcødé = weird; #name")
        local text = settings.serialize(s)
        expect(text).to_contain("[folders]\n1 = D:\\Clone Hero\\Songs\n2 = \\\\nas\\music\n")
        expect(text:sub(1, 1)).to_be(";")
        local back, problems = settings.parse(text)
        expect(back).to_equal(s)
        expect(problems).to_equal({})
    end)
end)

describe("settings.load and save", function()
    local settings, dir, path
    before_each(function()
        settings = require("roadie.settings")
        dir = fs.tmpdir("roadie-settings")
        path = fs.join(dir, "settings.ini")
    end)
    after_each(function() fs.rmrf(dir) end)

    it("gives empty settings and no problems when the file doesn't exist", function()
        local s, problems = settings.load(path)
        expect(s.folders).to_equal({})
        expect(problems).to_equal({})
    end)

    it("saves and loads back", function()
        local s = settings.new()
        settings.add_folder(s, "D:\\Songs")
        expect(settings.save(s, path)).to_be(true)
        expect(fs.exists(path .. ".tmp")).to_be(false)
        expect(settings.load(path)).to_equal(s)
    end)

    it("replaces an existing file", function()
        fs.write(path, "[folders]\n1 = D:\\Old\n")
        local s = settings.new()
        settings.add_folder(s, "D:\\New")
        settings.save(s, path)
        expect(settings.load(path).folders).to_equal({ { id = 1, path = "D:\\New" } })
    end)

    it("recovers the .tmp file left by a save that stopped halfway", function()
        fs.write(path .. ".tmp", "[folders]\n1 = D:\\Saved\n")
        expect(settings.load(path).folders).to_equal({ { id = 1, path = "D:\\Saved" } })
    end)

    it("returns parse problems from the file", function()
        fs.write(path, "[folders]\nx = D:\\A\n")
        local _, problems = settings.load(path)
        expect(#problems).to_be(1)
    end)

    it("reports a file it can't read, and gives empty settings", function()
        local s, problems = settings.load(path, function() return nil, "Permission denied" end)
        expect(s.folders).to_equal({})
        expect(problems[1]).to_contain("could not read " .. path .. ": Permission denied")
    end)

    it("reports an unreadable .tmp file", function()
        local calls = 0
        local _, problems = settings.load(path, function()
            calls = calls + 1
            if calls == 1 then return nil, "No such file or directory" end
            return nil, "Permission denied"
        end)
        expect(problems[1]).to_contain("Permission denied")
    end)

    it("returns the reason when saving fails", function()
        local ok, err = settings.save(settings.new(), fs.join(dir, "missing", "settings.ini"))
        expect(ok).to_be_nil()
        expect(err).to_contain("could not save")
    end)

    it("returns the reason when the rename fails", function()
        local real = os.rename
        rawset(os, "rename", function() return nil, "locked" end)
        local ok, err = settings.write_file(path, "x")
        rawset(os, "rename", real)
        expect(ok).to_be_nil()
        expect(err).to_be("locked")
    end)
end)
