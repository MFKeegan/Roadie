-- main.lua loaded straight from the repo with stubbed UE4SS globals
-- (the e2e tests cover it again from a real install folder).

describe("main.lua", function()
    local lines, binds, queued, songs_node
    before_each(function()
        lines, binds, queued = {}, {}, {}
        print = function(s) lines[#lines + 1] = s end
        Key = { F7 = 118 }
        RegisterKeyBind = function(key, fn) binds[#binds + 1] = { key = key, fn = fn } end
        ExecuteInGameThread = function(fn) queued[#queued + 1] = fn end
        songs_node = { __files = {} }
        IterateGameDirectories = function()
            return { Game = { Binaries = { Win64 = { ue4ss = { Mods = { Roadie = { Songs = songs_node } } } } } } }
        end
    end)

    local function out() return table.concat(lines) end
    local function load() dofile("mod/Roadie/Scripts/main.lua") end

    it("logs the version, scans, and installs hooks", function()
        load()
        expect(out()).to_contain("Roadie 0.0.0-dev loading")
        expect(out()).to_contain("Found 0 custom song(s)")
        expect(out()).to_contain("Hooks installed")
        expect(#binds).to_be(1)
    end)

    it("warns when the Songs folder is missing", function()
        IterateGameDirectories = function() return { Game = {} } end
        load()
        expect(out()).to_contain("Songs folder not found")
    end)

    it("logs each skipped folder and lists songs in debug mode", function()
        require("roadie.config").debug = true
        songs_node.Broken = { __files = { { __name = "song.ogg", __absolute_path = "z" } } }
        songs_node.Good = { __files = {
            { __name = "song.ini", __absolute_path = "tests/fixtures/Songs/Good Song/song.ini" },
            { __name = "notes.mid", __absolute_path = "x" },
            { __name = "song.ogg", __absolute_path = "y" },
        } }
        load()
        expect(out()).to_contain("Skipping Broken: missing song.ini")
        expect(out()).to_contain("Found 1 custom song(s)")
        expect(out()).to_contain("The Fixtures - Test Riff [Good]")
    end)

    it("gives the game hooks the song list, a rescan and the settings menu", function()
        local ctx
        package.loaded["roadie.hooks"] = { install = function(c) ctx = c end }
        songs_node.Good = { __files = {
            { __name = "song.ini", __absolute_path = "tests/fixtures/Songs/Good Song/song.ini" },
            { __name = "notes.mid", __absolute_path = "x" },
            { __name = "song.ogg", __absolute_path = "y" },
        } }
        load()
        expect(ctx.config).to_be(require("roadie.config"))
        expect(#ctx.state.songs).to_be(1)
        expect(ctx.menu.app).to_be(ctx.state)
        expect(ctx.menu:folders()[1].builtin).to_be(true)
        songs_node.Good = nil
        ctx.rescan()
        expect(#ctx.state.songs).to_be(0)
        expect(ctx.menu:rescan().ok).to_be(true)
    end)

    it("rescans when the key is pressed", function()
        load()
        songs_node.Broken = { __files = { { __name = "song.ogg", __absolute_path = "z" } } }
        lines = {}
        binds[1].fn()
        queued[1]()
        expect(out()).to_contain("Skipping Broken")
    end)
end)
