-- notes.chart (Moonscraper's .chart format) parsing.

-- Builds a .chart file. sections: list of { name, lines }.
local function chart_text(sections, opts)
    opts = opts or {}
    local out = {}
    for _, s in ipairs(sections) do
        out[#out + 1] = "[" .. s[1] .. "]"
        out[#out + 1] = "{"
        for _, line in ipairs(s[2]) do out[#out + 1] = "  " .. line end
        out[#out + 1] = "}"
    end
    return table.concat(out, opts.newline or "\r\n") .. "\r\n"
end

local SONG = { "Song", { 'Name = "My Song"', 'Artist = "My Band"', "Resolution = 192" } }
local SYNC = { "SyncTrack", { "0 = TS 4", "0 = B 120000" } }

local function with_track(name, lines, extra)
    local sections = { SONG, SYNC }
    for _, s in ipairs(extra or {}) do sections[#sections + 1] = s end
    sections[#sections + 1] = { name, lines }
    return chart_text(sections)
end

local function summary(list)
    local out = {}
    for _, n in ipairs(list) do out[#out + 1] = n.tick .. " " .. table.concat(n.lanes, "+") .. " " .. n.type end
    return out
end

describe("chart.read_metadata", function()
    local chart
    before_each(function() chart = require("roadie.chart") end)

    it("reads the song's details from [Song]", function()
        local m = chart.read_metadata(chart_text({ { "Song", {
            'Name = "My Song"', 'Artist = "My Band"', 'Charter = "Me"', 'Album = "Album"',
            'Year = ", 2026"', 'Genre = "rock"', "Offset = 0.25", "Resolution = 480",
            "PreviewStart = 12.5", "PreviewEnd = 20", "Difficulty = 3", 'MusicStream = "song.ogg"',
        } } }))
        expect(m).to_equal({
            name = "My Song", artist = "My Band", charter = "Me", album = "Album", year = 2026, genre = "rock",
            offset_ms = 250, preview_start_ms = 12500, preview_end_ms = 20000, difficulty = 3,
        })
    end)

    it("treats keys case-insensitively and accepts unquoted values", function()
        local m = chart.read_metadata("[Song]\n{\nname = Plain\nARTIST=Loud\n}\n")
        expect(m.name).to_be("Plain")
        expect(m.artist).to_be("Loud")
    end)

    it("returns empty details when [Song] is missing or empty", function()
        expect(chart.read_metadata("")).to_equal({})
        expect(chart.read_metadata("[Song]\n{\n  Name = \"\"\n  Year = \"\"\n}")).to_equal({})
    end)

    it("handles a UTF-8 byte order mark and non-ASCII text", function()
        local m = chart.read_metadata("\239\187\191[Song]\n{\n  Name = \"Café\"\n}\n")
        expect(m.name).to_be("Café")
    end)

    it("reads UTF-16 files in either byte order", function()
        local function utf16(s, big)
            local out = { big and "\254\255" or "\255\254" }
            for _, c in utf8.codes(s) do
                local units = c < 0x10000 and { c } or { 0xD800 + ((c - 0x10000) >> 10), 0xDC00 + ((c - 0x10000) & 0x3FF) }
                for _, u in ipairs(units) do out[#out + 1] = string.pack(big and ">I2" or "<I2", u) end
            end
            return table.concat(out)
        end
        local text = "[Song]\r\n{\r\n  Name = \"Café 🎸\"\r\n}\r\n[ExpertSingle]\r\n{\r\n  0 = N 0 0\r\n}\r\n"
        for _, big in ipairs({ false, true }) do
            expect(chart.read_metadata(utf16(text, big)).name).to_be("Café 🎸")
            expect(#chart.parse(utf16(text, big)).tracks.guitar.expert.notes).to_be(1)
        end
    end)

    it("replaces broken UTF-16 surrogates and ignores an odd last byte", function()
        local le = function(...) local t = {} for _, u in ipairs({ ... }) do t[#t + 1] = string.pack("<I2", u) end return table.concat(t) end
        expect(chart.to_utf8("\255\254" .. le(0x41, 0xD800, 0x42, 0xDC00) .. "\0")).to_be("A\239\191\189B\239\191\189")
        expect(chart.to_utf8("\255\254" .. le(0xD83C))).to_be("\239\191\189")
        expect(chart.to_utf8("plain")).to_be("plain")
    end)

    it("stops reading after [Song]", function()
        local m = chart.read_metadata("[Song]\n{\nName = A\n}\n[Song]\n{\nName = B\n}\n")
        expect(m.name).to_be("A")
    end)
end)

describe("chart.parse", function()
    local chart
    before_each(function() chart = require("roadie.chart") end)

    describe("file structure", function()
        it("parses a minimal chart", function()
            local c = assert(chart.parse(with_track("ExpertSingle", { "0 = N 0 0" })))
            expect(c.format).to_be("chart")
            expect(c.resolution).to_be(192)
            expect(c.metadata.name).to_be("My Song")
            expect(c.metadata.resolution).to_be_nil()
            expect(c.offset_ms).to_be(0)
            expect(#c.tracks.guitar.expert.notes).to_be(1)
            expect(c.vocals).to_be_nil()
        end)

        it("defaults to resolution 192 without [Song]", function()
            local c = assert(chart.parse(chart_text({ SYNC, { "ExpertSingle", { "192 = N 0 0" } } })))
            expect(c.resolution).to_be(192)
            expect(c.tracks.guitar.expert.notes[1].time).to_be_close(0.5)
        end)

        it("rejects a bad Resolution", function()
            for _, bad in ipairs({ "0", "-192", "abc", "19.5" }) do
                local c, err = chart.parse(chart_text({ { "Song", { "Resolution = " .. bad } } }))
                expect(c).to_be_nil()
                expect(err).to_be("invalid Resolution: " .. bad)
            end
        end)

        it("uses Offset from [Song]", function()
            local c = chart.parse(chart_text({ { "Song", { "Offset = -0.5" } } }))
            expect(c.offset_ms).to_be(-500)
        end)

        it("accepts LF and CR line endings, tabs and extra spaces", function()
            local text = chart_text({ SONG, SYNC, { "ExpertSingle", { "0 = N 0 0", "\t192   =   N   1   0  " } } }, { newline = "\n" })
            expect(#chart.parse(text).tracks.guitar.expert.notes).to_be(2)
            text = chart_text({ SONG, SYNC, { "ExpertSingle", { "0 = N 0 0", "192 = N 1 0" } } }, { newline = "\r" })
            expect(#chart.parse(text).tracks.guitar.expert.notes).to_be(2)
        end)

        it("skips malformed lines", function()
            local c = chart.parse(with_track("ExpertSingle", {
                "0 = N 0 0", "garbage", "= N 1 0", "x = N 1 0", "10 = N", "20 = N 1", "30 = Q 1 0", "-5 = N 1 0",
            }))
            expect(#c.tracks.guitar.expert.notes).to_be(1)
        end)

        it("ignores unknown sections and instruments", function()
            local c = chart.parse(chart_text({ SONG, SYNC,
                { "ExpertBanjo", { "0 = N 0 0" } }, { "Whatever", { "0 = N 0 0" } }, { "ExpertSingle", { "0 = N 0 0" } } }))
            local names = {}
            for k in pairs(c.tracks) do names[#names + 1] = k end
            expect(names).to_equal({ "guitar" })
        end)

        it("maps every instrument and difficulty", function()
            local sections = { SONG, SYNC }
            for diff in pairs(chart.DIFFICULTIES) do
                for inst in pairs(chart.INSTRUMENTS) do
                    sections[#sections + 1] = { diff .. inst, { "0 = N 0 0" } }
                end
            end
            local c = chart.parse(chart_text(sections))
            for diff_name, diff in pairs(chart.DIFFICULTIES) do
                for inst_name, inst in pairs(chart.INSTRUMENTS) do
                    local track = c.tracks[inst] and c.tracks[inst][diff]
                    if not track then error("missing " .. diff_name .. inst_name) end
                    expect(#track.notes).to_be(1)
                end
            end
        end)

        it("leaves out difficulties with no notes", function()
            local c = chart.parse(with_track("ExpertSingle", { "0 = S 2 192", '0 = E "solo"' }))
            expect(c.tracks.guitar).to_be_nil()
        end)
    end)

    describe("sync track", function()
        it("reads tempos and time signatures with times", function()
            local c = chart.parse(chart_text({ SONG, { "SyncTrack", {
                "0 = TS 4", "0 = B 120000", "0 = A 0", "768 = TS 6 3", "768 = B 60000", "960 = TS 7 0",
            } } }))
            expect(#c.tempos).to_be(2)
            expect(c.tempos[2]).to_equal({ tick = 768, bpm = 60, time = 2.0 })
            expect(c.time_signatures).to_equal({
                { tick = 0, numerator = 4, denominator = 4, time = 0 },
                { tick = 768, numerator = 6, denominator = 8, time = 2.0 },
                { tick = 960, numerator = 7, denominator = 1, time = 3.0 },
            })
        end)

        it("supports fractional BPM (thousandths)", function()
            local c = chart.parse(chart_text({ SONG, { "SyncTrack", { "0 = B 123456" } } }))
            expect(c.tempos[1].bpm).to_be_close(123.456)
        end)

        it("skips zero tempos and impossible time signatures", function()
            local c = chart.parse(chart_text({ SONG, { "SyncTrack", { "0 = B 0", "0 = TS 0", "0 = TS 4 9", "0 = B abc" } } }))
            expect(#c.tempos).to_be(1)
            expect(c.tempos[1].bpm).to_be(120)
            expect(c.time_signatures).to_equal({})
        end)
    end)

    describe("5-fret notes", function()
        it("reads lanes, opens and sustains", function()
            local c = chart.parse(with_track("ExpertSingle", {
                "0 = N 0 0", "192 = N 1 96", "384 = N 2 0", "576 = N 3 0", "768 = N 4 0", "960 = N 7 192",
            }))
            local n = c.tracks.guitar.expert.notes
            expect(#n).to_be(6)
            expect(n[1].lanes).to_equal({ "green" })
            expect(n[2]).to_equal({ tick = 192, time = 0.5, lanes = { "red" }, lengths = { red = 96 },
                length = 96, end_time = 0.75, type = "strum" })
            expect(n[5].lanes).to_equal({ "orange" })
            expect(n[6].lanes).to_equal({ "open" })
        end)

        it("groups notes on one tick into a chord, in fret order", function()
            local c = chart.parse(with_track("ExpertSingle", { "0 = N 4 0", "0 = N 0 192", "0 = N 2 96" }))
            local n = c.tracks.guitar.expert.notes[1]
            expect(n.lanes).to_equal({ "green", "yellow", "orange" })
            expect(n.lengths).to_equal({ green = 192, yellow = 96, orange = 0 })
            expect(n.length).to_be(192)
        end)

        it("merges duplicate notes, keeping the longer sustain", function()
            local c = chart.parse(with_track("ExpertSingle", { "0 = N 0 50", "0 = N 0 100" }))
            expect(c.tracks.guitar.expert.notes[1].lengths).to_equal({ green = 100 })
        end)

        it("finds natural HOPOs within 65/192 of a beat of a different note", function()
            local c = chart.parse(with_track("ExpertSingle", {
                "0 = N 0 0",
                "65 = N 1 0",               -- close, different fret: HOPO
                "130 = N 1 0",              -- same fret again: strum
                "196 = N 2 0",              -- 66 ticks later: strum
                "250 = N 0 0", "250 = N 1 0", -- chords are never natural HOPOs
                "300 = N 1 0",              -- fret was in the chord before: strum
                "350 = N 2 0",              -- HOPO
            }))
            expect(summary(c.tracks.guitar.expert.notes)).to_equal({
                "0 green strum", "65 red hopo", "130 red strum", "196 yellow strum",
                "250 green+red strum", "300 red strum", "350 yellow hopo",
            })
        end)

        it("scales the HOPO distance with the resolution", function()
            local text = chart_text({ { "Song", { "Resolution = 480" } }, { "ExpertSingle", {
                "0 = N 0 0", "162 = N 1 0", "400 = N 2 0", "563 = N 3 0",
            } } })
            expect(summary(chart.parse(text).tracks.guitar.expert.notes)).to_equal({
                "0 green strum", "162 red hopo", "400 yellow strum", "563 blue strum",
            })
        end)

        it("flips strum/HOPO on forced notes (N 5)", function()
            local c = chart.parse(with_track("ExpertSingle", {
                "0 = N 0 0", "0 = N 5 0",       -- first note forced: HOPO
                "48 = N 1 0", "48 = N 5 0",     -- natural HOPO forced: strum
                "500 = N 0 0", "500 = N 2 0", "500 = N 5 0", -- forced chord: HOPO
                "900 = N 5 0",                  -- forced flag alone: no note
            }))
            expect(summary(c.tracks.guitar.expert.notes)).to_equal({ "0 green hopo", "48 red strum", "500 green+yellow hopo" })
        end)

        it("marks taps (N 6), which beat forcing", function()
            local c = chart.parse(with_track("ExpertSingle", { "0 = N 0 0", "0 = N 6 0", "300 = N 1 0", "300 = N 5 0", "300 = N 6 0" }))
            expect(summary(c.tracks.guitar.expert.notes)).to_equal({ "0 green tap", "300 red tap" })
        end)

        it("honours hopo_frequency and eighthnote_hopo", function()
            local text = with_track("ExpertSingle", { "0 = N 0 0", "96 = N 1 0" })
            expect(chart.parse(text).tracks.guitar.expert.notes[2].type).to_be("strum")
            expect(chart.parse(text, { eighthnote_hopo = true }).tracks.guitar.expert.notes[2].type).to_be("hopo")
            expect(chart.parse(text, { hopo_frequency = 100 }).tracks.guitar.expert.notes[2].type).to_be("hopo")
            expect(chart.parse(text, { hopo_frequency = 50, eighthnote_hopo = true }).tracks.guitar.expert.notes[2].type).to_be("strum")
        end)

        it("drops sustains at or under sustain_cutoff_threshold", function()
            local text = with_track("ExpertSingle", { "0 = N 0 64", "192 = N 1 65" })
            local n = chart.parse(text, { sustain_cutoff_threshold = 64 }).tracks.guitar.expert.notes
            expect(n[1].length).to_be(0)
            expect(n[2].length).to_be(65)
            expect(chart.parse(text).tracks.guitar.expert.notes[1].length).to_be(64)
        end)

        it("reads star power and solos", function()
            local c = chart.parse(with_track("ExpertSingle", {
                "0 = N 0 0", "0 = S 2 384", "0 = S 0 100", '192 = E solo', "384 = E soloend",
                "768 = E soloend", '800 = E "solo"',
            }))
            local t = c.tracks.guitar.expert
            expect(t.star_power).to_equal({ { tick = 0, length = 384, time = 0, end_time = 1.0 } })
            expect(t.solos).to_equal({ { tick = 192, length = 192, time = 0.5, end_time = 1.0 } })
        end)
    end)

    describe("6-fret (GHL) notes", function()
        it("reads white, black and open lanes", function()
            local c = chart.parse(with_track("ExpertGHLGuitar", {
                "0 = N 0 0", "200 = N 1 0", "400 = N 2 0", "600 = N 3 0", "800 = N 4 0", "1000 = N 8 0",
                "1200 = N 7 0", "1400 = N 0 0", "1400 = N 3 0", "1400 = N 6 0",
            }))
            expect(summary(c.tracks.ghl_guitar.expert.notes)).to_equal({
                "0 w1 strum", "200 w2 strum", "400 w3 strum", "600 b1 strum", "800 b2 strum", "1000 b3 strum",
                "1200 open strum", "1400 w1+b1 tap",
            })
        end)

        it("treats GHL bass the same way", function()
            local c = chart.parse(with_track("HardGHLBass", { "0 = N 8 0" }))
            expect(c.tracks.ghl_bass.hard.notes[1].lanes).to_equal({ "b3" })
        end)
    end)

    describe("drums", function()
        local function drums(lines, opts) return chart.parse(with_track("ExpertDrums", lines), opts).tracks.drums.expert end
        local function lanes(track)
            local out = {}
            for _, n in ipairs(track.notes) do
                local flags = {}
                for _, f in ipairs({ "cymbal", "accent", "ghost", "double_kick" }) do if n[f] then flags[#flags + 1] = f end end
                out[#out + 1] = n.tick .. " " .. n.lane .. (#flags > 0 and " " .. table.concat(flags, ",") or "")
            end
            return out
        end

        it("reads 4-lane drums, with no cymbals unless marked", function()
            local t = drums({ "0 = N 0 0", "0 = N 1 0", "192 = N 2 0", "192 = N 3 0", "384 = N 4 0", "384 = N 32 0" })
            expect(t.five_lane).to_be(false)
            expect(t.pro).to_be(false)
            expect(lanes(t)).to_equal({ "0 kick", "0 red", "192 yellow", "192 blue", "384 kick double_kick", "384 green" })
        end)

        it("reads pro drums cymbal markers (66-68)", function()
            local t = drums({ "0 = N 2 0", "0 = N 66 0", "100 = N 3 0", "100 = N 67 0", "200 = N 4 0", "200 = N 68 0", "300 = N 2 0" })
            expect(t.pro).to_be(true)
            expect(lanes(t)).to_equal({ "0 yellow cymbal", "100 blue cymbal", "200 green cymbal", "300 yellow" })
        end)

        it("can force pro drums on or off", function()
            expect(drums({ "0 = N 2 0" }, { pro_drums = true }).pro).to_be(true)
            local t = drums({ "0 = N 2 0", "0 = N 66 0" }, { pro_drums = false })
            expect(t.pro).to_be(false)
            expect(t.notes[1].cymbal).to_be(false)
        end)

        it("reads accents (34-38) and ghosts (40-44)", function()
            local t = drums({ "0 = N 1 0", "0 = N 34 0", "100 = N 2 0", "100 = N 41 0", "200 = N 4 0", "200 = N 37 0" })
            expect(lanes(t)).to_equal({ "0 red accent", "100 yellow ghost", "200 green accent" })
        end)

        it("detects 5-lane drums from lane 5, where yellow and orange are cymbals", function()
            local t = drums({ "0 = N 1 0", "100 = N 2 0", "200 = N 3 0", "300 = N 4 0", "400 = N 5 0", "400 = N 68 0" })
            expect(t.five_lane).to_be(true)
            expect(t.pro).to_be(false)
            expect(lanes(t)).to_equal({ "0 red", "100 yellow cymbal", "200 blue", "300 orange cymbal", "400 green" })
        end)

        it("can force 5-lane on or off", function()
            expect(drums({ "0 = N 4 0" }, { five_lane_drums = true }).notes[1].lane).to_be("orange")
            local t = drums({ "0 = N 4 0", "0 = N 5 0" }, { five_lane_drums = false })
            expect(t.five_lane).to_be(false)
            expect(lanes(t)).to_equal({ "0 green" })
        end)

        it("reads star power, fills and rolls", function()
            local t = drums({ "0 = N 0 0", "0 = S 2 192", "192 = S 64 192", "384 = S 65 96", "576 = S 66 96" })
            expect(#t.star_power).to_be(1)
            expect(t.fills).to_equal({ { tick = 192, length = 192, time = 0.5, end_time = 1.0 } })
            expect(t.rolls).to_equal({
                { tick = 384, length = 96, time = 1.0, end_time = 1.25 },
                { tick = 576, length = 96, time = 1.5, end_time = 1.75, double = true },
            })
        end)
    end)

    describe("global events", function()
        local function events(lines)
            return chart.parse(chart_text({ SONG, SYNC, { "Events", lines }, { "ExpertSingle", { "0 = N 0 0", "1536 = N 0 0" } } }))
        end

        it("reads sections and other events", function()
            local c = events({ '0 = E "section Intro"', '768 = E "section Verse 1"', '1536 = E "end"', "1600 = E crowd_clap" })
            expect(c.sections).to_equal({
                { tick = 0, time = 0, name = "Intro" },
                { tick = 768, time = 2.0, name = "Verse 1" },
            })
            expect(#c.events).to_be(2)
            expect(c.events[1]).to_equal({ tick = 1536, time = 4.0, text = "end" })
            expect(c.events[2].text).to_be("crowd_clap")
            expect(c.events[2].time).to_be_close(1600 / 192 * 0.5)
        end)

        it("reads lyrics and vocal phrases", function()
            local c = events({
                '0 = E "phrase_start"', '0 = E "lyric Hel-"', '96 = E "lyric lo"', '192 = E "phrase_end"',
                '384 = E "phrase_start"', '384 = E "lyric world"',
                '768 = E "phrase_start"', '768 = E "lyric again"',
            })
            expect(c.vocals.notes).to_equal({})
            expect(c.vocals.lyrics).to_equal({
                { tick = 0, time = 0, text = "Hel-" }, { tick = 96, time = 0.25, text = "lo" },
                { tick = 384, time = 1.0, text = "world" }, { tick = 768, time = 2.0, text = "again" },
            })
            -- a start ends the open phrase; the last one runs to the chart's last tick
            expect(c.vocals.phrases).to_equal({
                { tick = 0, length = 192, time = 0, end_time = 0.5 },
                { tick = 384, length = 384, time = 1.0, end_time = 2.0 },
                { tick = 768, length = 768, time = 2.0, end_time = 4.0 },
            })
        end)
    end)
end)
