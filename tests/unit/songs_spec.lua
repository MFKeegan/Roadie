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

    describe("details from notes.chart", function()
        local FROM_CHART = { name = "Chart Name", artist = "Chart Artist", album = "Chart Album", year = 2020 }
        local function chart_meta(fields) return spy(function() return fields end) end

        it("reads them when there's no song.ini", function()
            local read = chart_meta(FROM_CHART)
            local s = songs.read_song("x", node({ "notes.chart", "song.ogg" }), meta(VALID), read)
            expect(read.calls[1][1]).to_be("/songs/x/notes.chart")
            expect(s.name).to_be("Chart Name")
            expect(s.artist).to_be("Chart Artist")
            expect(s.year).to_be(2020)
            expect(s.chart).to_be("/songs/x/notes.chart")
        end)

        it("fills in what song.ini leaves out, without overriding it", function()
            local s = songs.read_song("x", node({ "song.ini", "notes.chart", "song.ogg" }),
                meta({ name = "Ini Name", artist = "", album = "Ini Album" }), chart_meta(FROM_CHART))
            expect(s.name).to_be("Ini Name")
            expect(s.artist).to_be("Chart Artist")
            expect(s.album).to_be("Ini Album")
            expect(s.year).to_be(2020)
        end)

        it("isn't read when song.ini has name and artist", function()
            local read = chart_meta(FROM_CHART)
            songs.read_song("x", node({ "song.ini", "notes.chart", "song.ogg" }), meta(VALID), read)
            expect(#read.calls).to_be(0)
        end)

        it("uses notes.chart even when notes.mid is the chart played", function()
            local s = songs.read_song("x", node({ "notes.mid", "notes.chart", "song.ogg" }), meta(VALID), chart_meta(FROM_CHART))
            expect(s.name).to_be("Chart Name")
            expect(s.chart).to_be("/songs/x/notes.mid")
        end)

        it("names notes.chart when it is missing name or artist", function()
            local _, reason = songs.read_song("x", node({ "notes.chart", "song.ogg" }), meta(VALID), chart_meta({ artist = "A" }))
            expect(reason).to_be("notes.chart is missing name")
            _, reason = songs.read_song("x", node({ "notes.chart", "song.ogg" }), meta(VALID), chart_meta({ name = "N" }))
            expect(reason).to_be("notes.chart is missing artist")
        end)

        it("still blames song.ini when both lack a name", function()
            local _, reason = songs.read_song("x", node({ "song.ini", "notes.chart", "song.ogg" }), meta({ artist = "A" }), chart_meta({}))
            expect(reason).to_be("song.ini is missing name")
        end)

        it("reports an unreadable notes.chart when there's no song.ini", function()
            local _, reason = songs.read_song("x", node({ "notes.chart", "song.ogg" }), meta(VALID), function() return nil, "locked" end)
            expect(reason).to_be("missing song.ini, and could not read notes.chart: locked")
        end)

        it("ignores an unreadable notes.chart when song.ini exists", function()
            local _, reason = songs.read_song("x", node({ "song.ini", "notes.chart", "song.ogg" }), meta({ name = "N" }),
                function() return nil, "locked" end)
            expect(reason).to_be("song.ini is missing artist")
        end)

        it("reads the real file by default", function()
            local s = songs.read_song("Chart Only", {
                __files = {
                    { __name = "notes.chart", __absolute_path = "tests/fixtures/Songs/Chart Only/notes.chart" },
                    { __name = "song.ogg", __absolute_path = "tests/fixtures/Songs/Chart Only/song.ogg" },
                },
            })
            expect(s.name).to_be("Chart Riff")
            expect(s.artist).to_be("The Fixtures")
            expect(s.year).to_be(2026)
            expect(s.genre).to_be("rock")
            expect(s.preview_start_ms).to_be(0)
        end)

        it("passes on a missing file", function()
            local m, err = songs.read_chart_metadata("tests/fixtures/does-not-exist.chart")
            expect(m).to_be_nil()
            expect(err).to_contain("does-not-exist")
        end)
    end)

    describe("chart options", function()
        local function options(fields)
            local f = { name = "N", artist = "A" }
            for k, v in pairs(fields) do f[k] = v end
            return songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg" }), meta(f)).chart_options
        end

        it("are unset by default", function()
            expect(options({})).to_equal({})
        end)

        it("reads song.ini's chart settings", function()
            expect(options({
                hopo_frequency = "170", eighthnote_hopo = "1", sustain_cutoff_threshold = "64",
                pro_drums = "True", five_lane_drums = "False",
            })).to_equal({
                hopo_frequency = 170, eighthnote_hopo = true, sustain_cutoff_threshold = 64,
                pro_drums = true, five_lane_drums = false,
            })
        end)

        it("treats 0, -1 and junk tick values as unset", function()
            expect(options({ hopo_frequency = "0", sustain_cutoff_threshold = "-1" })).to_equal({})
            expect(options({ hopo_frequency = "fast" })).to_equal({})
        end)

        it("accepts the usual spellings of true and false", function()
            for _, yes in ipairs({ "true", "TRUE", "1", "yes", "on" }) do expect(options({ pro_drums = yes }).pro_drums).to_be(true) end
            for _, no in ipairs({ "false", "0", "no", "off", "maybe" }) do expect(options({ pro_drums = no }).pro_drums).to_be(false) end
            expect(options({ pro_drums = "" }).pro_drums).to_be_nil()
        end)

        it("reads delay as the audio offset", function()
            local s = songs.read_song("x", node({ "song.ini", "notes.mid", "song.ogg" }), meta({ name = "N", artist = "A", delay = "-150" }))
            expect(s.delay_ms).to_be(-150)
        end)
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
        local root = { c = dir("c", { "song.ogg" }), a = dir("a", { "song.ogg" }), b = dir("b", { "song.ogg" }) }
        local _, problems = songs.scan(root, meta(VALID))
        expect({ problems[1].folder, problems[2].folder, problems[3].folder }).to_equal({ "a", "b", "c" })
    end)

    describe("song packs in subfolders", function()
        local SONG = { "song.ini", "notes.mid", "song.ogg" }

        it("finds songs nested in pack folders, with path ids", function()
            local root = {
                Pack = { __files = { { __name = "cover.png" } },
                    ["Tier 1"] = { __files = {}, Song = dir("Song", SONG) },
                    Other = dir("Other", SONG),
                },
                Top = dir("Top", SONG),
            }
            local found, problems = songs.scan(root, meta(VALID))
            local ids = {}
            for _, s in ipairs(found) do ids[#ids + 1] = s.id end
            table.sort(ids)
            expect(ids).to_equal({ "Pack/Other", "Pack/Tier 1/Song", "Top" })
            expect(problems).to_equal({})
        end)

        it("treats a folder with song files as a song even if it has subfolders", function()
            local song = dir("Song", SONG)
            song.Stems = dir("Stems", SONG)
            local found = songs.scan({ Song = song }, meta(VALID))
            expect(#found).to_be(1)
            expect(found[1].id).to_be("Song")
        end)

        it("reports a broken song inside a pack by its path", function()
            local root = { Pack = { __files = {}, Bad = dir("Bad", { "song.ini", "song.ogg" }) } }
            local _, problems = songs.scan(root, meta(VALID))
            expect(problems).to_equal({ { folder = "Pack/Bad", reason = "missing chart (notes.mid or notes.chart)" } })
        end)

        it("skips folders with nothing song-like, like artwork and videos", function()
            local root = {
                Pack = { __files = {}, Highways = dir("Highways", { "blue.png", "red.png" }), Video = dir("Video", { "video.webm" }) },
                Empty = dir("Empty", {}),
            }
            local found, problems = songs.scan(root, meta(VALID))
            expect(found).to_equal({})
            expect(problems).to_equal({})
        end)

        it("reports a folder with audio but no song.ini or chart", function()
            local _, problems = songs.scan({ Pack = { __files = {}, Half = dir("Half", { "guitar.ogg", "cover.png" }) } }, meta(VALID))
            expect(problems).to_equal({ { folder = "Pack/Half", reason = "missing song.ini" } })
        end)

        it("stops at MAX_DEPTH folders deep", function()
            local root = {}
            local cur = root
            for i = 1, songs.MAX_DEPTH + 1 do
                cur["d" .. i] = { __files = {} }
                cur = cur["d" .. i]
            end
            cur.Song = dir("Song", SONG)
            local found, problems = songs.scan(root, meta(VALID))
            expect(#found).to_be(0)
            expect(problems[1].reason).to_contain("nested too deeply")
            expect(select(2, problems[1].folder:gsub("/", ""))).to_be(songs.MAX_DEPTH - 1)
        end)

        it("finds a song exactly MAX_DEPTH folders deep", function()
            local root = {}
            local cur = root
            for i = 1, songs.MAX_DEPTH - 1 do
                cur["d" .. i] = { __files = {} }
                cur = cur["d" .. i]
            end
            cur.Song = dir("Song", SONG)
            expect(#songs.scan(root, meta(VALID))).to_be(1)
        end)
    end)

    it("orders songs with the same artist and name by id", function()
        local root = { b = dir("b", { "song.ini", "notes.mid", "song.ogg" }), a = dir("a", { "song.ini", "notes.mid", "song.ogg" }) }
        local found = songs.scan(root, meta(VALID))
        expect({ found[1].id, found[2].id }).to_equal({ "a", "b" })
    end)

    it("records each song's folder", function()
        local root = { Good = dir("Good", { "song.ini", "notes.mid", "song.ogg" }) }
        root.Good.__absolute_path = "/songs/Good"
        expect(songs.scan(root, meta(VALID))[1].folder).to_be("/songs/Good")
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

describe("songs.load_chart", function()
    local songs
    before_each(function() songs = require("roadie.songs") end)

    local CHART = "[ExpertSingle]\n{\n0 = N 0 0\n}\n"

    local function reader(data) return spy(function() return data end) end

    it("parses notes.chart as .chart", function()
        local read = reader(CHART)
        local c = assert(songs.load_chart({ chart = "/s/x/notes.chart", chart_options = {} }, read))
        expect(read.calls[1][1]).to_be("/s/x/notes.chart")
        expect(c.format).to_be("chart")
        expect(#c.tracks.guitar.expert.notes).to_be(1)
    end)

    it("parses anything else as MIDI", function()
        local data = require("lib.midi_writer").file({ { { 0, "name", "PART BASS" }, { 0, "note", 96, 0 } } })
        local c = assert(songs.load_chart({ chart = "/s/x/notes.mid", chart_options = {} }, reader(data)))
        expect(c.format).to_be("mid")
        expect(#c.tracks.bass.expert.notes).to_be(1)
    end)

    it("passes the song's chart options to the parser", function()
        local text = "[ExpertSingle]\n{\n0 = N 0 0\n96 = N 1 0\n}\n"
        local plain = songs.load_chart({ chart = "a.chart", chart_options = {} }, reader(text))
        local eighth = songs.load_chart({ chart = "a.chart", chart_options = { eighthnote_hopo = true } }, reader(text))
        expect(plain.tracks.guitar.expert.notes[2].type).to_be("strum")
        expect(eighth.tracks.guitar.expert.notes[2].type).to_be("hopo")
    end)

    it("uses song.ini's delay over the chart's Offset", function()
        local text = "[Song]\n{\nOffset = 1\n}\n" .. CHART
        expect(songs.load_chart({ chart = "a.chart", chart_options = {} }, reader(text)).offset_ms).to_be(1000)
        expect(songs.load_chart({ chart = "a.chart", chart_options = {}, delay_ms = 20 }, reader(text)).offset_ms).to_be(20)
    end)

    it("reports a file it can't read", function()
        local c, err = songs.load_chart({ chart = "/nope/notes.chart" }, function() return nil, "gone" end)
        expect(c).to_be_nil()
        expect(err).to_be("could not read /nope/notes.chart: gone")
    end)

    it("reports a file it can't parse", function()
        local c, err = songs.load_chart({ chart = "/s/notes.mid" }, reader("not midi"))
        expect(c).to_be_nil()
        expect(err).to_be("could not parse /s/notes.mid: not a MIDI file")
    end)

    it("reports a chart with no notes", function()
        local c, err = songs.load_chart({ chart = "/s/notes.chart" }, reader("[Song]\n{\n}\n"))
        expect(c).to_be_nil()
        expect(err).to_be("chart has no notes: /s/notes.chart")
    end)

    it("loads every checked-in fixture song from disk", function()
        local P = "tests/fixtures/Songs/"
        local function fx(folder, files)
            local list = {}
            for _, n in ipairs(files) do list[#list + 1] = { __name = n, __absolute_path = P .. folder .. "/" .. n } end
            return { __files = list }
        end
        local found = songs.scan({
            ["Good Song"] = fx("Good Song", { "song.ini", "notes.mid", "song.ogg" }),
            ["Chart Only"] = fx("Chart Only", { "notes.chart", "song.ogg" }),
        })
        expect(#found).to_be(2)
        local by_id = {}
        for _, s in ipairs(found) do by_id[s.id] = assert(songs.load_chart(s)) end

        local mid = by_id["Good Song"]
        expect(#mid.tracks.guitar.expert.notes).to_be(6)
        expect(#mid.tracks.guitar.expert.star_power).to_be(1)
        expect(#mid.sections).to_be(2)

        local chart = by_id["Chart Only"]
        expect(chart.metadata.name).to_be("Chart Riff")
        local types = {}
        for _, n in ipairs(chart.tracks.guitar.expert.notes) do types[#types + 1] = n.type end
        expect(types).to_equal({ "strum", "strum", "hopo", "strum", "strum", "strum", "hopo" })
        expect(chart.tracks.drums.expert.pro).to_be(true)
        expect(chart.tempos[2].time).to_be_close(2.0)
        expect(chart.tracks.guitar.expert.notes[7].time).to_be_close(2 + 192 / 192 * 60 / 140)
    end)
end)
