-- The Roadie Settings menu's actions, on an app with in-memory folders.

local MOD = "C:\\Game\\Mods\\Roadie"

describe("settings_menu", function()
    local menu, a, saved, write_fails, trees
    before_each(function()
        print = function() end
        saved, write_fails = nil, false
        trees = {}
        local app = require("roadie.app")
        a = app.new({
            find_mod_dir = function()
                return { __absolute_path = MOD, Songs = { __absolute_path = MOD .. "\\Songs", __files = {} } }, "<Project>"
            end,
            list_dir = function(path) return trees[path], "folder not found" end,
            read_settings = function()
                if saved then return saved end
                return nil, "No such file or directory"
            end,
            write_settings = function(_, text)
                if write_fails then return nil, "Permission denied" end
                saved = text
                return true
            end,
            parse_ini = function(path)
                return { song = { name = path:match("([^\\]+)\\song%.ini$"), artist = "A" } }
            end,
        })
        a:rescan()
        menu = require("roadie.settings_menu").new(a)
    end)

    local function song_folder(path, name)
        local p = path .. "\\" .. name
        return { __absolute_path = path, [name] = { __absolute_path = p, __files = {
            { __name = "song.ini", __absolute_path = p .. "\\song.ini" },
            { __name = "notes.mid", __absolute_path = p .. "\\notes.mid" },
            { __name = "song.ogg", __absolute_path = p .. "\\song.ogg" },
        } } }
    end

    it("lists Roadie's own Songs folder first", function()
        expect(menu:folders()).to_equal({
            { id = 0, path = MOD .. "\\Songs", builtin = true, scanned = true, songs = 0 },
        })
    end)

    it("adds a folder, saves it, and marks it not scanned yet", function()
        local r = menu:add_folder('"D:\\Clone Hero\\Songs"')
        expect(r.ok).to_be(true)
        expect(r.message).to_be("Added D:\\Clone Hero\\Songs. Rescan to load its songs.")
        expect(r.folder).to_equal({ id = 1, path = "D:\\Clone Hero\\Songs" })
        expect(saved).to_contain("1 = D:\\Clone Hero\\Songs")
        expect(menu:folders()[2]).to_equal({ id = 1, path = "D:\\Clone Hero\\Songs", builtin = false, scanned = false })
    end)

    it("shows song counts and errors after a rescan", function()
        trees["D:\\CH"] = song_folder("D:\\CH", "Song")
        menu:add_folder("D:\\CH")
        menu:add_folder("E:\\Gone")
        local r = menu:rescan()
        expect(r).to_equal({ ok = true, message = "Found 1 song(s)", songs = 1, problems = 0 })
        local rows = menu:folders()
        expect(rows[2]).to_equal({ id = 1, path = "D:\\CH", builtin = false, scanned = true, songs = 1 })
        expect(rows[3]).to_equal({ id = 2, path = "E:\\Gone", builtin = false, scanned = true, songs = 0, error = "folder not found" })
    end)

    it("mentions skipped folders after a rescan", function()
        trees["D:\\CH"] = { __absolute_path = "D:\\CH", Bad = {
            __absolute_path = "D:\\CH\\Bad", __files = { { __name = "song.ogg", __absolute_path = "D:\\CH\\Bad\\song.ogg" } },
        } }
        menu:add_folder("D:\\CH")
        expect(menu:rescan().message).to_be("Found 0 song(s), skipped 1 folder(s) with problems")
    end)

    it("rejects a bad folder without saving", function()
        local r = menu:add_folder("Songs")
        expect(r.ok).to_be(false)
        expect(r.message).to_contain("full path")
        expect(saved).to_be_nil()
    end)

    it("rejects Roadie's own Songs folder", function()
        expect(menu:add_folder(MOD .. "\\Songs").message).to_contain("Roadie's own Songs folder")
    end)

    it("keeps the old settings when saving fails", function()
        write_fails = true
        local r = menu:add_folder("D:\\CH")
        expect(r.ok).to_be(false)
        expect(r.message).to_contain("Permission denied")
        expect(a.settings.folders).to_equal({})
    end)

    it("edits a folder, which needs a rescan again", function()
        trees["D:\\CH"] = song_folder("D:\\CH", "Song")
        menu:add_folder("D:\\CH")
        menu:rescan()
        local r = menu:edit_folder(1, "E:\\CH")
        expect(r.ok).to_be(true)
        expect(r.message).to_be("Changed to E:\\CH. Rescan to load its songs.")
        expect(menu:folders()[2].scanned).to_be(false)
        expect(saved).to_contain("1 = E:\\CH")
    end)

    it("removes a folder", function()
        menu:add_folder("D:\\CH")
        local r = menu:remove_folder(1)
        expect(r.ok).to_be(true)
        expect(r.message).to_be("Removed D:\\CH. Rescan to update the song list.")
        expect(#menu:folders()).to_be(1)
        expect(saved).not_to_contain("D:\\CH")
    end)

    it("reports unknown folder ids", function()
        expect(menu:edit_folder(5, "D:\\X").message).to_be("no song folder with id 5")
        expect(menu:remove_folder(5).message).to_be("no song folder with id 5")
    end)

    it("won't edit or remove Roadie's own Songs folder", function()
        expect(menu:edit_folder(0, "D:\\X")).to_equal({ ok = false, message = "Roadie's own Songs folder can't be changed" })
        expect(menu:remove_folder(0)).to_equal({ ok = false, message = "Roadie's own Songs folder can't be removed" })
    end)

    it("picks up settings.ini edited by hand on rescan", function()
        trees["D:\\CH"] = song_folder("D:\\CH", "Song")
        saved = "[folders]\n7 = D:\\CH\n"
        expect(menu:rescan().songs).to_be(1)
        expect(menu:folders()[2].id).to_be(7)
    end)
end)
