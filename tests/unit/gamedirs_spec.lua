describe("gamedirs", function()
    local gamedirs
    before_each(function() gamedirs = require("roadie.gamedirs") end)

    local function tree_with_songs(songs_node)
        return { Game = { Binaries = { Win64 = { ue4ss = { Mods = { Roadie = { Songs = songs_node } } } } } } }
    end

    describe("walk", function()
        it("follows a path", function()
            local leaf = {}
            expect(gamedirs._walk({ a = { b = leaf } }, { "a", "b" })).to_be(leaf)
        end)

        it("matches folder names case-insensitively", function()
            local leaf = {}
            expect(gamedirs._walk({ binaries = { WIN64 = { leaf = leaf } } }, { "Binaries", "Win64", "Leaf" })).to_be(leaf)
        end)

        it("prefers an exact match over a case-insensitive one", function()
            local exact, other = { id = "exact" }, { id = "other" }
            expect(gamedirs._walk({ songs = other, Songs = exact }, { "Songs" })).to_be(exact)
        end)

        it("returns nil when a folder is missing", function()
            expect(gamedirs._walk({ a = {} }, { "a", "b", "c" })).to_be_nil()
        end)

        it("returns nil when the path hits a non-table", function()
            expect(gamedirs._walk({ a = "file" }, { "a", "b" })).to_be_nil()
            expect(gamedirs._walk({ a = "file" }, { "a" })).to_be_nil()
        end)

        it("returns the start node for an empty path", function()
            local start = {}
            expect(gamedirs._walk(start, {})).to_be(start)
        end)
    end)

    describe("find_songs_dir", function()
        it("finds Mods/Roadie/Songs under the game's Binaries/Win64/ue4ss", function()
            local songs = {}
            IterateGameDirectories = function() return tree_with_songs(songs) end
            local node, where = gamedirs.find_songs_dir()
            expect(node).to_be(songs)
            expect(where).to_contain("Mods\\Roadie\\Songs")
        end)

        it("returns nil plus where it looked when the folder is missing", function()
            IterateGameDirectories = function() return { Game = { Binaries = {} } } end
            local node, where = gamedirs.find_songs_dir()
            expect(node).to_be_nil()
            expect(where).to_contain("Songs")
        end)

        local broken = {
            { "the function doesn't exist", nil },
            { "it throws", function() error("boom") end },
            { "it returns nil", function() return nil end },
            { "it returns a non-table", function() return "nope" end },
            { "the result has no Game entry", function() return {} end },
        }
        for _, b in ipairs(broken) do
            it("reports IterateGameDirectories as unavailable when " .. b[1], function()
                IterateGameDirectories = b[2]
                local node, where = gamedirs.find_songs_dir()
                expect(node).to_be_nil()
                expect(where).to_be("IterateGameDirectories unavailable")
            end)
        end
    end)
end)
