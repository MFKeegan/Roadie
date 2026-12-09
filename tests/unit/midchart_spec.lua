-- notes.mid (Rock Band / Clone Hero layout) parsing, plus a check that the
-- same song in .chart and .mid parses the same.

local W = require("lib.midi_writer")

local TEMPO = { { 0, "name", "tempo" }, { 0, "tempo", 120 }, { 0, "ts", 4, 2 } }

-- File with the tempo track plus `name` holding `events`. Resolution 480.
local function song(name, events, extra_tracks, opts)
    local track = { { 0, "name", name } }
    for _, e in ipairs(events) do track[#track + 1] = e end
    local tracks = { TEMPO, track }
    for _, t in ipairs(extra_tracks or {}) do tracks[#tracks + 1] = t end
    return W.file(tracks, opts)
end

local function summary(list)
    local out = {}
    for _, n in ipairs(list) do out[#out + 1] = n.tick .. " " .. table.concat(n.lanes, "+") .. " " .. n.type end
    return out
end

local function drum_summary(track)
    local out = {}
    for _, n in ipairs(track.notes) do
        local flags = {}
        for _, f in ipairs({ "cymbal", "accent", "ghost", "double_kick" }) do if n[f] then flags[#flags + 1] = f end end
        out[#out + 1] = n.tick .. " " .. n.lane .. (#flags > 0 and " " .. table.concat(flags, ",") or "")
    end
    return out
end

describe("midchart.parse", function()
    local midchart
    before_each(function() midchart = require("roadie.midchart") end)

    describe("file structure", function()
        it("reads resolution, tempos and time signatures from the first track", function()
            local data = W.file({
                { { 0, "tempo", 120 }, { 0, "ts", 4, 2 }, { 1920, "tempo", 60 }, { 1920, "ts", 6, 3 } },
                { { 0, "name", "PART GUITAR" }, { 0, "tempo", 200 }, { 0, "note", 96, 0 } },
            }, { division = 480 })
            local c = assert(midchart.parse(data))
            expect(c.format).to_be("mid")
            expect(c.resolution).to_be(480)
            expect(c.metadata).to_equal({})
            expect(c.offset_ms).to_be(0)
            expect(#c.tempos).to_be(2)
            expect(c.tempos[2].bpm).to_be_close(60)
            expect(c.tempos[2].time).to_be_close(2)
            expect(c.time_signatures).to_equal({
                { tick = 0, numerator = 4, denominator = 4, time = 0 },
                { tick = 1920, numerator = 6, denominator = 8, time = 2.0 },
            })
        end)

        it("passes on reader errors", function()
            local c, err = midchart.parse("nope")
            expect(c).to_be_nil()
            expect(err).to_be("not a MIDI file")
        end)

        it("rejects a file with no tracks", function()
            local c, err = midchart.parse("MThd" .. string.pack(">I4I2I2I2", 6, 1, 0, 480))
            expect(c).to_be_nil()
            expect(err).to_be("MIDI file has no tracks")
        end)

        it("skips bad tempo and time signature events", function()
            local data = W.file({
                { { 0, "raw", "\255\81\3\0\0\0" }, { 0, "raw", "\255\81\2\1\1" }, { 0, "raw", "\255\88\4\0\2\24\8" },
                  { 0, "raw", "\255\88\4\4\9\24\8" }, { 0, "raw", "\255\88\1\4" } },
            })
            local c = midchart.parse(data)
            expect(#c.tempos).to_be(1)
            expect(c.tempos[1].bpm).to_be(120)
            expect(c.time_signatures).to_equal({})
        end)

        it("matches track names loosely and uses the first of duplicates", function()
            local data = W.file({ TEMPO,
                { { 0, "name", "  part bass " }, { 0, "note", 96, 0 } },
                { { 0, "name", "PART BASS" }, { 0, "note", 97, 0 }, { 480, "note", 97, 0 } },
                { { 0, "name", "PART REAL_GUITAR" }, { 0, "note", 96, 0 } },
                { { 0, "note", 96, 0 } },
            })
            local c = midchart.parse(data)
            expect(#c.tracks.bass.expert.notes).to_be(1)
            local names = {}
            for k in pairs(c.tracks) do names[#names + 1] = k end
            expect(names).to_equal({ "bass" })
        end)

        it("maps every instrument track name", function()
            for name, inst in pairs(midchart.TRACKS) do
                if inst ~= "vocals" and inst ~= "events" then
                    local note = inst:sub(1, 4) == "ghl_" and 95 or 96
                    local c = midchart.parse(song(name, { { 0, "note", note, 0 } }))
                    if not (c.tracks[inst] and c.tracks[inst].expert) then error(name .. " not read as " .. inst) end
                end
            end
        end)
    end)

    describe("5-fret notes", function()
        it("reads each difficulty's lanes and pairs note-offs", function()
            local events = {}
            for i, base in ipairs({ 60, 72, 84, 96 }) do
                for lane = 0, 4 do events[#events + 1] = { lane * 960 + i, "note", base + lane, 0 } end
            end
            local c = midchart.parse(song("PART GUITAR", events))
            for _, diff in ipairs({ "easy", "medium", "hard", "expert" }) do
                local lanes = {}
                for _, n in ipairs(c.tracks.guitar[diff].notes) do lanes[#lanes + 1] = n.lanes[1] end
                expect(lanes).to_equal({ "green", "red", "yellow", "blue", "orange" })
            end
        end)

        it("groups chords and keeps sustains longer than a third of a beat", function()
            local c = midchart.parse(song("PART GUITAR", {
                { 0, "note", 96, 480 }, { 0, "note", 98, 160 }, { 960, "note", 100, 161 },
            }))
            local n = c.tracks.guitar.expert.notes
            expect(n[1].lanes).to_equal({ "green", "yellow" })
            expect(n[1].lengths).to_equal({ green = 480, yellow = 0 })
            expect(n[1].end_time).to_be_close(0.5)
            expect(n[2].length).to_be(161)
        end)

        it("honours sustain_cutoff_threshold", function()
            local data = song("PART GUITAR", { { 0, "note", 96, 200 } })
            expect(midchart.parse(data, { sustain_cutoff_threshold = 240 }).tracks.guitar.expert.notes[1].length).to_be(0)
            expect(midchart.parse(data).tracks.guitar.expert.notes[1].length).to_be(200)
        end)

        it("finds natural HOPOs within 170/480 of a beat", function()
            local c = midchart.parse(song("PART GUITAR", {
                { 0, "note", 96, 0 }, { 170, "note", 97, 0 }, { 341, "note", 98, 0 },
            }))
            expect(summary(c.tracks.guitar.expert.notes)).to_equal({ "0 green strum", "170 red hopo", "341 yellow strum" })
        end)

        it("honours eighthnote_hopo and hopo_frequency", function()
            local data = song("PART GUITAR", { { 0, "note", 96, 0 }, { 240, "note", 97, 0 } })
            expect(midchart.parse(data).tracks.guitar.expert.notes[2].type).to_be("strum")
            expect(midchart.parse(data, { eighthnote_hopo = true }).tracks.guitar.expert.notes[2].type).to_be("hopo")
            expect(midchart.parse(data, { hopo_frequency = 300 }).tracks.guitar.expert.notes[2].type).to_be("hopo")
        end)

        it("applies force HOPO (+5) and force strum (+6) markers over their length", function()
            local c = midchart.parse(song("PART GUITAR", {
                { 0, "note", 96, 0 }, { 960, "note", 97, 0 }, { 1440, "note", 98, 0 },
                { 960, "note", 101, 600 },           -- covers 960 and 1440
                { 1920, "note", 96, 0 }, { 2000, "note", 97, 0 }, { 2000, "note", 102, 0 }, -- zero-length marker
                { 3000, "note", 89, 1 },             -- Hard's force HOPO: no effect on Expert
            }))
            expect(summary(c.tracks.guitar.expert.notes)).to_equal({
                "0 green strum", "960 red hopo", "1440 yellow hopo", "1920 green strum", "2000 red strum",
            })
        end)

        it("reads taps from note 104 and from Phase Shift sysex", function()
            local c = midchart.parse(song("PART GUITAR", {
                { 0, "note", 96, 0 }, { 0, "note", 104, 10 },
                { 960, "note", 97, 0 }, { 950, "ps", 3, 4, true }, { 970, "ps", 3, 4, false },
                { 1920, "note", 98, 0 }, { 1900, "ps", 0xFF, 4, true }, { 1950, "ps", 0xFF, 4, false },
                { 2880, "note", 99, 0 }, { 2870, "ps", 0, 4, true }, { 2890, "ps", 0, 4, false }, -- Easy only
            }))
            expect(summary(c.tracks.guitar.expert.notes)).to_equal({ "0 green tap", "960 red tap", "1920 yellow tap", "2880 blue strum" })
        end)

        it("reads open notes from Phase Shift sysex", function()
            local c = midchart.parse(song("PART GUITAR", {
                { 0, "note", 96, 0 }, { 0, "note", 98, 0 }, { 0, "ps", 3, 1, true }, { 1, "ps", 3, 1, false },
                { 480, "note", 97, 0 },
                { 960, "ps", 3, 1, true }, -- never turned off: ignored
                { 960, "note", 96, 0 },
            }))
            expect(summary(c.tracks.guitar.expert.notes)).to_equal({ "0 open strum", "480 red strum", "960 green strum" })
        end)

        it("ignores sysex that isn't Phase Shift's or is too short", function()
            local c = midchart.parse(song("PART GUITAR", {
                { 0, "note", 96, 0 }, { 0, "sysex", "XS\0\0\3\4\1\247" }, { 0, "sysex", "PS\0\0\3" },
                { 0, "sysex", "PS\0\0\9\4\1\247" },
            }))
            expect(c.tracks.guitar.expert.notes[1].type).to_be("strum")
        end)

        it("reads open notes one below green with ENHANCED_OPENS", function()
            local events = { { 0, "note", 95, 0 }, { 960, "note", 59, 0 } }
            local plain = midchart.parse(song("PART GUITAR", events))
            expect(plain.tracks.guitar).to_be_nil()
            table.insert(events, { 0, "text", "[ENHANCED_OPENS]" })
            local c = midchart.parse(song("PART GUITAR", events))
            expect(c.tracks.guitar.expert.notes[1].lanes).to_equal({ "open" })
            expect(c.tracks.guitar.easy.notes[1].lanes).to_equal({ "open" })
        end)

        it("shares star power and solos across difficulties", function()
            local c = midchart.parse(song("PART GUITAR", {
                { 0, "note", 96, 0 }, { 0, "note", 60, 0 }, { 0, "note", 116, 960 }, { 480, "note", 103, 480 },
            }))
            for _, diff in ipairs({ "easy", "expert" }) do
                expect(c.tracks.guitar[diff].star_power).to_equal({ { tick = 0, length = 960, time = 0, end_time = 1.0 } })
                expect(c.tracks.guitar[diff].solos).to_equal({ { tick = 480, length = 480, time = 0.5, end_time = 1.0 } })
            end
            expect(c.tracks.guitar.hard).to_be_nil()
        end)

        it("pairs repeated notes in order and keeps notes never turned off", function()
            local c = midchart.parse(song("PART GUITAR", {
                { 0, "on", 96 }, { 240, "off", 96 }, { 240, "on", 96 }, { 720, "off", 96 },
                { 960, "off", 97 }, { 1200, "on", 98 },
            }))
            local n = c.tracks.guitar.expert.notes
            expect(#n).to_be(3)
            expect(n[1].length).to_be(240)
            expect(n[2].length).to_be(480)
            expect(n[3].lanes).to_equal({ "yellow" })
            expect(n[3].length).to_be(0)
        end)
    end)

    describe("6-fret (GHL) notes", function()
        it("reads lanes, forcing and difficulties", function()
            local c = midchart.parse(song("PART GUITAR GHL", {
                { 0, "note", 94, 0 }, { 960, "note", 95, 0 }, { 1920, "note", 96, 0 }, { 2880, "note", 97, 0 },
                { 3840, "note", 98, 0 }, { 4800, "note", 99, 0 }, { 5760, "note", 100, 0 },
                { 5760, "note", 101, 0 }, -- force HOPO
                { 6000, "note", 95, 0 }, { 6000, "note", 102, 0 }, -- force strum
                { 0, "note", 58, 0 }, { 0, "note", 64, 0 },
            }))
            expect(summary(c.tracks.ghl_guitar.expert.notes)).to_equal({
                "0 open strum", "960 w1 strum", "1920 w2 strum", "2880 w3 strum",
                "3840 b1 strum", "4800 b2 strum", "5760 b3 hopo", "6000 w1 strum",
            })
            expect(summary(c.tracks.ghl_guitar.easy.notes)).to_equal({ "0 open+b3 strum" })
        end)
    end)

    describe("drums", function()
        it("reads 4-lane pro drums: cymbals unless tom-marked", function()
            local c = midchart.parse(song("PART DRUMS", {
                { 0, "note", 96, 0 }, { 0, "note", 98, 0 }, { 480, "note", 99, 0 }, { 960, "note", 100, 0 },
                { 1440, "note", 97, 0 }, { 1440, "note", 98, 0 }, { 1440, "note", 110, 10 },
                { 1920, "note", 99, 0 }, { 1920, "note", 111, 0 }, { 2400, "note", 100, 0 }, { 2400, "note", 112, 0 },
                { 2880, "note", 95, 0 },
            }))
            local t = c.tracks.drums.expert
            expect(t.pro).to_be(true)
            expect(t.five_lane).to_be(false)
            expect(drum_summary(t)).to_equal({
                "0 kick", "0 yellow cymbal", "480 blue cymbal", "960 green cymbal",
                "1440 red", "1440 yellow", "1920 blue", "2400 green", "2880 kick double_kick",
            })
        end)

        it("turns cymbals off when song.ini says pro_drums = False", function()
            local c = midchart.parse(song("PART DRUMS", { { 0, "note", 98, 0 } }), { pro_drums = false })
            expect(c.tracks.drums.expert.pro).to_be(false)
            expect(c.tracks.drums.expert.notes[1].cymbal).to_be(false)
        end)

        it("only treats note 95 as double kick on Expert", function()
            local c = midchart.parse(song("PART DRUMS", { { 0, "note", 95, 0 }, { 0, "note", 84, 0 } }))
            expect(drum_summary(c.tracks.drums.expert)).to_equal({ "0 kick double_kick" })
            expect(drum_summary(c.tracks.drums.hard)).to_equal({ "0 kick" })
        end)

        it("reads accents and ghosts only with ENABLE_CHART_DYNAMICS", function()
            local events = {
                { 0, "note", 97, 0, 127 }, { 480, "note", 98, 0, 1 }, { 960, "note", 96, 0, 127 }, { 1440, "note", 99, 0, 64 },
            }
            expect(drum_summary(midchart.parse(song("PART DRUMS", events)).tracks.drums.expert)).to_equal({
                "0 red", "480 yellow cymbal", "960 kick", "1440 blue cymbal",
            })
            table.insert(events, { 0, "text", "[ENABLE_CHART_DYNAMICS]" })
            expect(drum_summary(midchart.parse(song("PART DRUMS", events)).tracks.drums.expert)).to_equal({
                "0 red accent", "480 yellow cymbal,ghost", "960 kick", "1440 blue cymbal",
            })
        end)

        it("detects 5-lane drums from note 101 (or song.ini)", function()
            local c = midchart.parse(song("PART DRUMS", {
                { 0, "note", 97, 0 }, { 100, "note", 98, 0 }, { 200, "note", 99, 0 }, { 300, "note", 100, 0 }, { 400, "note", 101, 0 },
            }))
            local t = c.tracks.drums.expert
            expect(t.five_lane).to_be(true)
            expect(t.pro).to_be(false)
            expect(drum_summary(t)).to_equal({ "0 red", "100 yellow cymbal", "200 blue", "300 orange cymbal", "400 green" })
            local forced = midchart.parse(song("PART DRUMS", { { 0, "note", 100, 0 } }), { five_lane_drums = true })
            expect(forced.tracks.drums.expert.notes[1].lane).to_be("orange")
            local off = midchart.parse(song("PART DRUMS", { { 0, "note", 101, 0 } }), { five_lane_drums = false })
            expect(off.tracks.drums).to_be_nil()
        end)

        it("detects 5-lane from any difficulty", function()
            local c = midchart.parse(song("PART DRUMS", { { 0, "note", 65, 0 }, { 0, "note", 100, 0 } }))
            expect(c.tracks.drums.expert.notes[1].lane).to_be("orange")
        end)

        it("reads fills (one per tick across 120-124) and rolls", function()
            local c = midchart.parse(song("PART DRUMS", {
                { 0, "note", 96, 0 },
                { 480, "note", 120, 480 }, { 480, "note", 121, 480 }, { 480, "note", 124, 480 },
                { 1920, "note", 126, 240 }, { 2400, "note", 127, 240 },
            }))
            local t = c.tracks.drums.expert
            expect(t.fills).to_equal({ { tick = 480, length = 480, time = 0.5, end_time = 1.0 } })
            expect(t.rolls).to_equal({
                { tick = 1920, length = 240, time = 2.0, end_time = 2.25 },
                { tick = 2400, length = 240, time = 2.5, end_time = 2.75, double = true },
            })
        end)
    end)

    describe("vocals and events", function()
        it("reads sung notes with lyrics, lyrics and phrases", function()
            local c = midchart.parse(song("PART VOCALS", {
                { 0, "note", 105, 960 }, { 0, "note", 60, 240 }, { 0, "lyric", "Hel-" },
                { 240, "note", 64, 240 }, { 240, "lyric", "lo" },
                { 480, "lyric", "spoken" }, { 480, "text", "[play]" },
                { 1920, "note", 106, 480 }, { 1920, "note", 30, 0 }, { 1920, "note", 96, 0 },
            }))
            local v = c.vocals
            expect(v.notes).to_equal({
                { tick = 0, length = 240, pitch = 60, lyric = "Hel-", time = 0, end_time = 0.25 },
                { tick = 240, length = 240, pitch = 64, lyric = "lo", time = 0.25, end_time = 0.5 },
            })
            expect(v.lyrics).to_equal({
                { tick = 0, time = 0, text = "Hel-" }, { tick = 240, time = 0.25, text = "lo" }, { tick = 480, time = 0.5, text = "spoken" },
            })
            expect(v.phrases).to_equal({
                { tick = 0, length = 960, time = 0, end_time = 1.0 },
                { tick = 1920, length = 480, time = 2.0, end_time = 2.5 },
            })
            expect(c.tracks).to_equal({})
        end)

        it("has no vocals for an empty vocals track", function()
            expect(midchart.parse(song("PART VOCALS", { { 0, "note", 105, 10 } })).vocals).to_be_nil()
        end)

        it("reads sections in both styles and other events", function()
            local c = midchart.parse(song("EVENTS", {
                { 0, "text", "[section Intro]" }, { 960, "text", "[prc_verse_1]" }, { 1920, "text", "section_chorus" },
                { 2880, "text", "[end]" }, { 2880, "lyric", "[music_start]" },
            }))
            expect(c.sections).to_equal({
                { tick = 0, time = 0, name = "Intro" },
                { tick = 960, time = 1.0, name = "verse_1" },
                { tick = 1920, time = 2.0, name = "chorus" },
            })
            expect(c.events).to_equal({ { tick = 2880, time = 3.0, text = "end" }, { tick = 2880, time = 3.0, text = "music_start" } })
        end)
    end)
end)

describe("the same song in .chart and .mid", function()
    -- Expert guitar with chords, a natural HOPO, forced notes, a tap, an open,
    -- sustains and a tempo change, plus drums, sections and star power.
    local CHART = table.concat({
        "[Song]", "{", "  Resolution = 480", "}",
        "[SyncTrack]", "{", "  0 = TS 4", "  0 = B 120000", "  1920 = B 100000", "}",
        "[Events]", "{", '  0 = E "section Intro"', '  1920 = E "section Verse"', "}",
        "[ExpertSingle]", "{",
        "  0 = N 0 480", "  0 = N 1 480", "  0 = S 2 1920",
        "  960 = N 2 0", "  1080 = N 3 0", "  1200 = N 3 0", "  1200 = N 5 0",
        "  1920 = N 4 960", "  2880 = N 7 0", "  3000 = N 0 0", "  3000 = N 6 0",
        "}",
        "[ExpertDrums]", "{",
        "  0 = N 0 0", "  0 = N 2 0", "  0 = N 66 0", "  480 = N 1 0", "  960 = N 3 0", "  960 = N 32 0",
        "}",
    }, "\n")

    local MID = W.file({
        { { 0, "tempo", 120 }, { 0, "ts", 4, 2 }, { 1920, "tempo", 100 } },
        { { 0, "name", "EVENTS" }, { 0, "text", "[section Intro]" }, { 1920, "text", "[section Verse]" } },
        { { 0, "name", "PART GUITAR" }, { 0, "text", "[ENHANCED_OPENS]" },
          { 0, "note", 96, 480 }, { 0, "note", 97, 480 }, { 0, "note", 116, 1920 },
          { 960, "note", 98, 0 }, { 1080, "note", 99, 0 }, { 1200, "note", 99, 0 }, { 1200, "note", 101, 0 },
          { 1920, "note", 100, 960 }, { 2880, "note", 95, 0 }, { 3000, "note", 96, 0 }, { 3000, "note", 104, 0 } },
        { { 0, "name", "PART DRUMS" },
          { 0, "note", 96, 0 }, { 0, "note", 98, 0 }, { 480, "note", 97, 0 }, { 960, "note", 99, 0 }, { 960, "note", 111, 0 },
          { 960, "note", 95, 0 } },
    }, { division = 480 })

    local chart_song, mid_song
    before_all(function()
        chart_song = assert(require("roadie.chart").parse(CHART, { sustain_cutoff_threshold = 160 }))
        mid_song = assert(require("roadie.midchart").parse(MID))
    end)

    it("has the same guitar notes", function()
        expect(mid_song.tracks.guitar.expert.notes).to_equal(chart_song.tracks.guitar.expert.notes)
        expect(summary(mid_song.tracks.guitar.expert.notes)).to_equal({
            "0 green+red strum", "960 yellow strum", "1080 blue hopo", "1200 blue hopo",
            "1920 orange strum", "2880 open strum", "3000 green tap",
        })
    end)

    it("has the same drums", function()
        local strip = function(t) return { notes = t.notes, pro = t.pro, five_lane = t.five_lane } end
        expect(strip(mid_song.tracks.drums.expert)).to_equal(strip(chart_song.tracks.drums.expert))
    end)

    it("has the same timing, sections and star power", function()
        expect(#mid_song.tempos).to_be(#chart_song.tempos)
        for i, t in ipairs(mid_song.tempos) do
            expect(t.tick).to_be(chart_song.tempos[i].tick)
            expect(t.time).to_be_close(chart_song.tempos[i].time)
            expect(t.bpm).to_be_close(chart_song.tempos[i].bpm)
        end
        expect(mid_song.time_signatures).to_equal(chart_song.time_signatures)
        expect(mid_song.sections).to_equal(chart_song.sections)
        expect(mid_song.tracks.guitar.expert.star_power).to_equal(chart_song.tracks.guitar.expert.star_power)
    end)
end)
