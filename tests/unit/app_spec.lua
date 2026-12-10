-- The app's rescan across Roadie's Songs folder and the player's folders,
-- with in-memory folders and settings.

local MOD = "C:\\Game\\Mods\\Roadie"

-- A song folder node; the song's name comes from the folder name.
local function song(path)
    return { __absolute_path = path, __files = {
        { __name = "song.ini", __absolute_path = path .. "\\song.ini" },
        { __name = "notes.chart", __absolute_path = path .. "\\notes.chart" },
        { __name = "song.ogg", __absolute_path = path .. "\\song.ogg" },
    } }
end

local function folder(path, names)
    local node = { __absolute_path = path, __files = {} }
    for _, n in ipairs(names) do node[n] = song(path .. "\\" .. n) end
    return node
end

-- song.ini reader: name from the folder, "Broken" folders have no artist.
local function parse_ini(path)
    local name = path:match("([^\\]+)\\song%.ini$")
    return { song = { name = name, artist = name:find("Broken") and "" or "Artist" } }
end

local function fake(opts)
    opts = opts or {}
    local files = { [MOD .. "\\settings.ini"] = opts.settings }
    local trees = opts.trees or {}
    local mod = { __absolute_path = MOD, Songs = folder(MOD .. "\\Songs", opts.builtin or {}) }
    if opts.no_songs then mod.Songs = nil end
    if opts.no_path then mod.__absolute_path = nil end
    return {
        files = files,
        find_mod_dir = function()
            if opts.no_mod then return nil, "IterateGameDirectories unavailable" end
            return mod, "<Project>\\Mods\\Roadie"
        end,
        list_dir = function(path)
            if trees[path] == "throw" then error("boom") end
            if trees[path] then return trees[path] end
            return nil, "folder not found"
        end,
        read_settings = function(path)
            if files[path] then return files[path] end
            return nil, path .. ": No such file or directory"
        end,
        write_settings = function(path, text)
            if opts.read_only then return nil, "Permission denied" end
            files[path] = text
            return true
        end,
        parse_ini = parse_ini,
    }
end

describe("app", function()
    local app, lines
    before_each(function()
        lines = {}
        print = function(s) lines[#lines + 1] = s end
        app = require("roadie.app")
    end)
    local function out() return table.concat(lines) end

    it("scans Roadie's Songs folder with no settings file", function()
        local a = app.new(fake({ builtin = { "One", "Two" } }))
        a:rescan()
        expect(#a.songs).to_be(2)
        expect(a.songs[1].id).to_be("One")
        expect(a.songs[1].source).to_be(0)
        expect(a.songs_dir).to_be(MOD .. "\\Songs")
        expect(a.settings_path).to_be(MOD .. "\\settings.ini")
        expect(a.folders[0]).to_equal({ path = MOD .. "\\Songs", songs = 2 })
        expect(out()).to_contain("Found 2 custom song(s) in <Project>\\Mods\\Roadie\\Songs")
        expect(out()).not_to_contain("in total")
    end)

    it("adds songs from the player's folders, with folder-prefixed ids", function()
        local f = fake({
            builtin = { "Song" },
            settings = "[folders]\n1 = D:\\CH\n2 = E:\\More\n",
            trees = {
                ["D:\\CH"] = folder("D:\\CH", { "Song", "Other" }),
                ["E:\\More"] = folder("E:\\More", { "Song" }),
            },
        })
        local a = app.new(f)
        a:rescan()
        local ids = {}
        for _, s in ipairs(a.songs) do ids[#ids + 1] = s.id end
        expect(ids).to_equal({ "1:Other", "1:Song", "2:Song", "Song" })
        expect(a.folders[1]).to_equal({ path = "D:\\CH", songs = 2 })
        expect(a.folders[2]).to_equal({ path = "E:\\More", songs = 1 })
        expect(out()).to_contain("Found 2 custom song(s) in D:\\CH")
        expect(out()).to_contain("4 custom song(s) in total")
    end)

    it("shows problems in the player's folders by full path", function()
        local tree = folder("D:\\CH", {})
        tree.Pack = folder("D:\\CH\\Pack", { "Broken" })
        local a = app.new(fake({ settings = "[folders]\n1 = D:\\CH\n", trees = { ["D:\\CH"] = tree } }))
        a:rescan()
        expect(a.problems).to_equal({ { folder = "D:\\CH\\Pack\\Broken", reason = "song.ini is missing artist", source = 1 } })
        expect(out()).to_contain("Skipping D:\\CH\\Pack\\Broken: song.ini is missing artist")
    end)

    it("shows problems in Roadie's Songs folder by their folder name", function()
        local a = app.new(fake({ builtin = { "Broken" } }))
        a:rescan()
        expect(a.problems).to_equal({ { folder = "Broken", reason = "song.ini is missing artist", source = 0 } })
    end)

    it("warns about a player's folder it can't list and keeps going", function()
        local a = app.new(fake({
            settings = "[folders]\n1 = D:\\Gone\n2 = E:\\Boom\n3 = F:\\Ok\n",
            trees = { ["E:\\Boom"] = "throw", ["F:\\Ok"] = folder("F:\\Ok", { "Song" }) },
        }))
        a:rescan()
        expect(#a.songs).to_be(1)
        expect(a.folders[1]).to_equal({ path = "D:\\Gone", songs = 0, error = "folder not found" })
        expect(a.folders[2].error).to_contain("unexpected error:")
        expect(a.folders[2].error).to_contain("boom")
        expect(out()).to_contain("Can't scan song folder D:\\Gone: folder not found")
    end)

    it("warns about bad lines in settings.ini", function()
        local a = app.new(fake({ settings = "[folders]\nx = D:\\A\n" }))
        a:rescan()
        expect(out()).to_contain("settings.ini: [folders] 'x' is not a folder id")
    end)

    it("still scans the player's folders when Roadie's Songs folder is missing", function()
        local a = app.new(fake({ no_songs = true, settings = "[folders]\n1 = D:\\CH\n", trees = { ["D:\\CH"] = folder("D:\\CH", { "S" }) } }))
        a:rescan()
        expect(#a.songs).to_be(1)
        expect(a.songs_dir).to_be_nil()
        expect(a.folders[0]).to_equal({ songs = 0, error = "folder not found" })
        expect(out()).to_contain("Songs folder not found (<Project>\\Mods\\Roadie\\Songs). Create it and press F7 to rescan.")
    end)

    it("works without the mod folder, with settings it can't save", function()
        local a = app.new(fake({ no_mod = true }))
        a:rescan()
        expect(a.settings_path).to_be_nil()
        expect(a.settings.folders).to_equal({})
        expect(out()).to_contain("Songs folder not found (IterateGameDirectories unavailable)")
        local ok, err = a:save_settings()
        expect(ok).to_be_nil()
        expect(err).to_contain("can't find Roadie's mod folder")
    end)

    it("has no settings path when the mod folder has no full path", function()
        local a = app.new(fake({ no_path = true }))
        a:rescan()
        expect(a.settings_path).to_be_nil()
    end)

    it("rereads settings.ini on every rescan", function()
        local f = fake({ trees = { ["D:\\CH"] = folder("D:\\CH", { "S" }) } })
        local a = app.new(f)
        a:rescan()
        expect(#a.songs).to_be(0)
        f.files[MOD .. "\\settings.ini"] = "[folders]\n1 = D:\\CH\n"
        a:rescan()
        expect(#a.songs).to_be(1)
    end)

    it("saves its settings", function()
        local f = fake()
        local a = app.new(f)
        a:rescan()
        require("roadie.settings").add_folder(a.settings, "D:\\CH")
        expect(a:save_settings()).to_be(true)
        expect(f.files[MOD .. "\\settings.ini"]).to_contain("1 = D:\\CH")
    end)

    it("lists every song in debug mode", function()
        require("roadie.config").debug = true
        local a = app.new(fake({ settings = "[folders]\n1 = D:\\CH\n", trees = { ["D:\\CH"] = folder("D:\\CH", { "S" }) } }))
        a:rescan()
        require("roadie.config").debug = false
        expect(out()).to_contain("Artist - S [1:S]")
    end)

    it("lists and scans a 1,000-song player folder in packs quickly", function()
        local dirs = require("roadie.dirs")
        local lines_d, lines_f = { "?D" }, { "?F" }
        for p = 1, 50 do
            local pack = string.format("D:\\Lib\\Pack %02d", p)
            lines_d[#lines_d + 1] = pack
            for n = 1, 20 do
                local song_dir = string.format("%s\\Artist %02d - Song %02d", pack, p, n)
                lines_d[#lines_d + 1] = song_dir
                for _, f in ipairs({ "song.ini", "notes.chart", "song.ogg", "album.png" }) do
                    lines_f[#lines_f + 1] = song_dir .. "\\" .. f
                end
            end
        end
        local listing = table.concat(lines_d, "\r\n") .. "\r\n" .. table.concat(lines_f, "\r\n") .. "\r\n"
        local f = fake({ settings = "[folders]\n1 = D:\\Lib\n" })
        f.list_dir = function(path) return dirs.parse_listing(path, listing, "\\") end
        local a = app.new(f)
        local start = os.clock()
        a:rescan()
        local elapsed = os.clock() - start
        expect(#a.songs).to_be(1000)
        expect(a.songs[1].id).to_be("1:Pack 01/Artist 01 - Song 01")
        expect(elapsed).to_be_less_than(1)
    end)

    it("uses the real folder access by default", function()
        local a = app.new()
        expect(a.deps).to_equal({})
    end)
end)
