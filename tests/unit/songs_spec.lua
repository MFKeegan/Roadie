-- Song folder validation. Uses in-memory directory nodes and a stubbed
-- ini reader so each rule is tested on its own.

local function node(files)
    local list = {}
    for _, n in ipairs(files) do list[#list + 1] = { __name = n, __absolute_path = "/songs/x/" .. n } end
    return { __files = list }
end

local function meta(fields)
    return function() return { song = fields } end
end

local VALID = { name = "Name", artist = "Artist" }

describe("songs.read_song", function()
    local songs
    before_each(function() songs = require("roadie.songs") end)

    it("accepts the minimal valid song", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg" }), meta(VALID))
        expect(s.id).to_be("x")
        expect(s.name).to_be("Name")
        expect(s.artist).to_be("Artist")
        expect(s.chart).to_be("/songs/x/notes.mid")
        expect(s.audio).to_equal({ song = "/songs/x/song.ogg" })
    end)

    describe("rejects", function()
        local cases = {
            { "no song.ini", { "notes.mid", "song.ogg" }, VALID, "missing song.ini" },
            { "no [song] section", { "song.ini", "notes.mid", "song.ogg" }, nil, "song.ini has no [song] section" },
            { "missing name", { "song.ini", "notes.mid", "song.ogg" }, { artist = "A" }, "song.ini is missing name" },
            { "empty name", { "song.ini", "notes.mid", "song.ogg" }, { name = "", artist = "A" }, "song.ini is missing name" },
            { "missing artist", { "song.ini", "notes.mid", "song.ogg" }, { name = "N" }, "song.ini is missing artist" },
            { "empty artist", { "song.ini", "notes.mid", "song.ogg" }, { name = "N", artist = "" }, "song.ini is missing artist" },
            { "no chart", { "song.ini", "song.ogg" }, VALID, "missing chart (notes.mid or notes.chart)" },
            { "no audio", { "song.ini", "notes.mid" }, VALID, "no audio files (e.g. song.ogg, guitar.ogg)" },
            { "only unknown audio names", { "song.ini", "notes.mid", "preview.ogg", "crowd_2.ogg" }, VALID, "no audio files (e.g. song.ogg, guitar.ogg)" },
            { "known stem with unsupported extension", { "song.ini", "notes.mid", "song.flac", "song.m4a" }, VALID,
                "no audio files (e.g. song.ogg, guitar.ogg)" },
        }
        for _, c in ipairs(cases) do
            it(c[1], function()
                local parse = function() return c[3] and { song = c[3] } or { other = {} } end
                local s, reason = songs.read_song("x", node(c[2]), parse)
                expect(s).to_be_nil()
                expect(reason).to_be(c[4])
            end)
        end

        it("an unreadable song.ini, passing the error along", function()
            local s, reason = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg" }), function() return nil, "permission denied" end)
            expect(s).to_be_nil()
            expect(reason).to_be("could not read song.ini: permission denied")
        end)

        it("a folder with no __files list", function()
            local s, reason = songs.read_song("x", {}, meta(VALID))
            expect(s).to_be_nil()
            expect(reason).to_be("missing song.ini")
        end)
    end)

    it("prefers notes.mid over notes.chart", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.chart", "notes.mid", "song.ogg" }), meta(VALID))
        expect(s.chart).to_be("/songs/x/notes.mid")
    end)

    it("accepts notes.chart on its own", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.chart", "song.ogg" }), meta(VALID))
        expect(s.chart).to_be("/songs/x/notes.chart")
    end)

    it("matches file names case-insensitively", function()
        local s = songs.read_song("x", node({ "SONG.INI", "Notes.MID", "Guitar.OGG" }), meta(VALID))
        expect(s.chart).to_be("/songs/x/Notes.MID")
        expect(s.audio.guitar).to_be("/songs/x/Guitar.OGG")
    end)

    it("accepts every supported audio extension", function()
        for _, ext in ipairs({ "ogg", "opus", "wav", "mp3" }) do
            local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song." .. ext }), meta(VALID))
            expect(s.audio.song).to_be("/songs/x/song." .. ext)
        end
    end)

    it("accepts every known stem", function()
        local files = { "song.ini", "notes.mid" }
        local stems = {}
        for stem in pairs(songs.STEMS) do files[#files + 1] = stem .. ".ogg" stems[stem] = "/songs/x/" .. stem .. ".ogg" end
        expect(songs.read_song("x", node(files), meta(VALID)).audio).to_equal(stems)
    end)

    it("ignores non-audio files and unknown stems", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg", "album.png", "preview.ogg", "notes.txt" }), meta(VALID))
        expect(s.audio).to_equal({ song = "/songs/x/song.ogg" })
    end)

    it("ignores files without an extension", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg", "song" }), meta(VALID))
        expect(s.audio).to_equal({ song = "/songs/x/song.ogg" })
    end)

    it("reads optional metadata and converts numbers", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg" }), meta({
            name = "N", artist = "A", album = "Al", genre = "Rock", year = "1999", charter = "C",
            song_length = "183000", preview_start_time = "45000",
            diff_guitar = "4", diff_bass = "2", diff_drums = "6", diff_vocals = "-1",
        }))
        expect(s.album).to_be("Al")
        expect(s.genre).to_be("Rock")
        expect(s.year).to_be(1999)
        expect(s.charter).to_be("C")
        expect(s.length_ms).to_be(183000)
        expect(s.preview_start_ms).to_be(45000)
        expect(s.difficulty).to_equal({ guitar = 4, bass = 2, drums = 6, vocals = -1 })
    end)

    it("leaves non-numeric numbers as nil instead of failing", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg" }),
            meta({ name = "N", artist = "A", year = "nineteen", song_length = "" }))
        expect(s.year).to_be_nil()
        expect(s.length_ms).to_be_nil()
    end)

    it("falls back to 'frets' for the charter", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg" }), meta({ name = "N", artist = "A", frets = "F" }))
        expect(s.charter).to_be("F")
    end)

    it("prefers 'charter' over 'frets'", function()
        local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg" }), meta({ name = "N", artist = "A", charter = "C", frets = "F" }))
        expect(s.charter).to_be("C")
    end)

    it("uses the real ini reader by default", function()
        local n = {
            __files = {
                { __name = "song.ini", __absolute_path = "tests/fixtures/Songs/Good Song/song.ini" },
                { __name = "notes.mid", __absolute_path = "x" },
                { __name = "song.ogg", __absolute_path = "y" },
            },
        }
        expect(songs.read_song("Good Song", n).name).to_be("Test Riff")
    end)
end)

describe("songs.scan", function()
    local songs
    before_each(function() songs = require("roadie.songs") end)

    local function parse_by_path(by_folder)
        return function(path)
            local folder = path:match("/songs/(.-)/")
            return { song = by_folder[folder] }
        end
    end

    local function dir(folder, files)
        local list = {}
        for _, n in ipairs(files) do list[#list + 1] = { __name = n, __absolute_path = "/songs/" .. folder .. "/" .. n } end
        return { __files = list }
    end

    it("returns empty lists for an empty folder", function()
        local found, problems = songs.scan({ __files = {} }, meta(VALID))
        expect(found).to_equal({})
        expect(problems).to_equal({})
    end)

    it("ignores loose files and __ metadata keys in the songs folder", function()
        local root = { __files = { { __name = "README.txt" } }, __name = "Songs", __absolute_path = "/songs" }
        local found, problems = songs.scan(root, meta(VALID))
        expect(#found + #problems).to_be(0)
    end)

    it("splits valid songs from problems", function()
        local root = {
            Good = dir("Good", { "song.ini", "notes.mid", "song.ogg" }),
            Bad = dir("Bad", { "song.ini", "song.ogg" }),
        }
        local found, problems = songs.scan(root, parse_by_path({ Good = VALID, Bad = VALID }))
        expect(#found).to_be(1)
        expect(found[1].id).to_be("Good")
        expect(problems).to_equal({ { folder = "Bad", reason = "missing chart (notes.mid or notes.chart)" } })
    end)

    it("sorts songs by artist, then name, ignoring case", function()
        local root, by = {}, {}
        local entries = { { "s1", "beta", "Zed" }, { "s2", "Alpha", "b-side" }, { "s3", "alpha", "A-side" }, { "s4", "Gamma", "mid" } }
        for _, e in ipairs(entries) do
            root[e[1]] = dir(e[1], { "song.ini", "notes.mid", "song.ogg" })
            by[e[1]] = { artist = e[2], name = e[3] }
        end
        local found = songs.scan(root, parse_by_path(by))
        local order = {}
        for _, s in ipairs(found) do order[#order + 1] = s.id end
        expect(order).to_equal({ "s3", "s2", "s1", "s4" })
    end)

    it("reports a folder whose reader throws instead of aborting the scan", function()
        local root = {
            Good = dir("Good", { "song.ini", "notes.mid", "song.ogg" }),
            Boom = dir("Boom", { "song.ini", "notes.mid", "song.ogg" }),
        }
        local parse = function(path)
            if path:find("Boom") then error("kaboom") end
            return { song = VALID }
        end
        local found, problems = songs.scan(root, parse)
        expect(#found).to_be(1)
        expect(problems[1].folder).to_be("Boom")
        expect(problems[1].reason).to_contain("unexpected error:")
        expect(problems[1].reason).to_contain("kaboom")
    end)

    it("sorts problems by folder name", function()
        local root = { c = dir("c", {}), a = dir("a", {}), b = dir("b", {}) }
        local _, problems = songs.scan(root, meta(VALID))
        expect({ problems[1].folder, problems[2].folder, problems[3].folder }).to_equal({ "a", "b", "c" })
    end)

    it("works with the checked-in fixtures and the real ini reader", function()
        local P = "tests/fixtures/Songs/"
        local function fx(folder, files)
            local list = {}
            for _, n in ipairs(files) do list[#list + 1] = { __name = n, __absolute_path = P .. folder .. "/" .. n } end
            return { __files = list }
        end
        local found, problems = songs.scan({
            ["Good Song"] = fx("Good Song", { "song.ini", "notes.mid", "song.ogg", "Guitar.OGG", "album.png" }),
            NoChart = fx("NoChart", { "song.ini", "song.ogg" }),
            NoIni = fx("NoIni", { "notes.mid" }),
        })
        expect(#found).to_be(1)
        expect(found[1].name).to_be("Test Riff")
        expect(found[1].difficulty.guitar).to_be(4)
        expect(#problems).to_be(2)
    end)
end)
