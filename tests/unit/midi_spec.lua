-- Standard MIDI File reader.

local W = require("lib.midi_writer")

local function header(format, tracks, division)
    return "MThd" .. string.pack(">I4I2I2I2", 6, format, tracks, division)
end

local function chunk(id, body)
    return id .. string.pack(">I4", #body) .. body
end

describe("midi.parse", function()
    local midi
    before_each(function() midi = require("roadie.midi") end)

    it("reads the header and track names", function()
        local f = assert(midi.parse(W.file({ { { 0, "name", "first" } }, { { 0, "name", "PART GUITAR" } } }, { division = 192 })))
        expect(f.format).to_be(1)
        expect(f.division).to_be(192)
        expect(#f.tracks).to_be(2)
        expect(f.tracks[1].name).to_be("first")
        expect(f.tracks[2].name).to_be("PART GUITAR")
    end)

    it("reads notes with absolute ticks", function()
        local f = midi.parse(W.file({ { { 0, "note", 60, 100, 90 }, { 480, "note", 62, 0x3FFF, 1 } } }))
        local e = f.tracks[1].events
        expect(#e).to_be(4)
        expect(e[1]).to_equal({ tick = 0, type = "note", on = true, note = 60, velocity = 90, channel = 0 })
        expect(e[2]).to_equal({ tick = 100, type = "note", on = false, note = 60, velocity = 0, channel = 0 })
        expect(e[3].tick).to_be(480)
        expect(e[4].tick).to_be(480 + 0x3FFF)
    end)

    it("treats note-on with velocity 0 as note-off", function()
        local body = W.vlq(0) .. "\144\60\100" .. W.vlq(10) .. "\144\60\0" .. "\0\255\47\0"
        local f = midi.parse(header(0, 1, 480) .. chunk("MTrk", body))
        expect(f.tracks[1].events[2].on).to_be(false)
        expect(f.format).to_be(0)
    end)

    it("supports running status and skips other channel messages", function()
        local body = "\0\145\60\100" .. "\10\61\100" .. -- running status note-on, channel 1
            "\0\176\7\100" ..                       -- control change (2 data bytes)
            "\0\192\5" ..                           -- program change (1 data byte)
            "\0\208\5" ..                           -- channel pressure (1)
            "\0\224\0\64" ..                        -- pitch bend (2)
            "\0\160\60\1" ..                        -- aftertouch (2)
            "\5\129\60\0" ..                        -- note-off, channel 1
            "\0\255\47\0"
        local e = midi.parse(header(0, 1, 480) .. chunk("MTrk", body)).tracks[1].events
        expect(#e).to_be(3)
        expect(e[2]).to_equal({ tick = 10, type = "note", on = true, note = 61, velocity = 100, channel = 1 })
        expect(e[3]).to_equal({ tick = 15, type = "note", on = false, note = 60, velocity = 0, channel = 1 })
    end)

    it("reads meta and sysex events", function()
        local f = midi.parse(W.file({ {
            { 0, "tempo", 120 }, { 0, "ts", 6, 3 }, { 10, "lyric", "la" }, { 20, "text", "[section intro]" },
            { 30, "sysex", "PS\0\0\3\1\1\247" }, { 40, "raw", "\247\2\1\2" },
        } }))
        local e = f.tracks[1].events
        expect(e[1]).to_equal({ tick = 0, type = "meta", meta = midi.META.TEMPO, data = "\7\161\32" })
        expect(e[2].data).to_be("\6\3\24\8")
        expect(e[3]).to_equal({ tick = 10, type = "meta", meta = midi.META.LYRIC, data = "la" })
        expect(e[5]).to_equal({ tick = 30, type = "sysex", data = "PS\0\0\3\1\1\247" })
        expect(e[6]).to_equal({ tick = 40, type = "sysex", data = "\1\2" })
    end)

    it("stops a track at End of Track", function()
        local body = "\0\144\60\100" .. "\0\255\47\0" .. "\0\144\61\100"
        local e = midi.parse(header(0, 1, 480) .. chunk("MTrk", body)).tracks[1].events
        expect(#e).to_be(1)
    end)

    it("reads a track without End of Track", function()
        local e = midi.parse(header(0, 1, 480) .. chunk("MTrk", "\0\144\60\100")).tracks[1].events
        expect(#e).to_be(1)
    end)

    it("skips unknown chunks and ignores trailing bytes", function()
        local f = midi.parse(header(1, 1, 480) .. chunk("XFIH", "junk") .. W.track({ { 0, "name", "x" } }) .. "\0\0")
        expect(#f.tracks).to_be(1)
        expect(f.tracks[1].name).to_be("x")
    end)

    it("accepts a longer header", function()
        local f = midi.parse("MThd" .. string.pack(">I4I2I2I2", 8, 1, 1, 96) .. "\0\0" .. W.track({}))
        expect(f.division).to_be(96)
        expect(#f.tracks).to_be(1)
    end)

    it("keeps the first track name", function()
        local f = midi.parse(W.file({ { { 0, "name", "a" }, { 1, "name", "b" } } }))
        expect(f.tracks[1].name).to_be("a")
    end)

    describe("rejects", function()
        local cases = {
            { "empty input", "", "not a MIDI file" },
            { "a non-MIDI file", "OggS" .. string.rep("\0", 20), "not a MIDI file" },
            { "a short header", "MThd" .. string.pack(">I4", 2) .. "\0\1" .. string.rep("\0", 8), "not a MIDI file" },
            { "a header past the end", "MThd" .. string.pack(">I4I2I2I2", 60, 1, 1, 480), "not a MIDI file" },
            { "SMPTE timing", header(1, 0, 0xE728), "SMPTE timing is not supported" },
            { "division 0", header(1, 0, 0), "invalid timing division 0" },
            { "a truncated chunk", header(1, 1, 480) .. "MTrk" .. string.pack(">I4", 100) .. "\0\144", "truncated MIDI file" },
            { "a bad delta time", header(1, 1, 480) .. chunk("MTrk", "\255\255\255\255\0"), "bad delta time in track 1" },
            { "a delta with no event", header(1, 1, 480) .. chunk("MTrk", "\0"), "truncated event in track 1" },
            { "a cut-off meta type", header(1, 1, 480) .. chunk("MTrk", "\0\255"), "truncated meta event in track 1" },
            { "a cut-off meta body", header(1, 1, 480) .. chunk("MTrk", "\0\255\1\5ab"), "truncated meta event in track 1" },
            { "a cut-off sysex", header(1, 1, 480) .. chunk("MTrk", "\0\240\9ab"), "truncated sysex event in track 1" },
            { "a system message", header(1, 1, 480) .. chunk("MTrk", "\0\242\0\0"), "unsupported event 0xF2 in track 1" },
            { "data with no status", header(1, 1, 480) .. chunk("MTrk", "\0\60\100"), "data byte without a status byte in track 1" },
            { "a cut-off note", header(1, 1, 480) .. chunk("MTrk", "\0\144\60"), "truncated channel event in track 1" },
            { "a bad second track", header(1, 2, 480) .. W.track({}) .. chunk("MTrk", "\0\60"), "data byte without a status byte in track 2" },
        }
        for _, c in ipairs(cases) do
            it(c[1], function()
                local f, err = midi.parse(c[2])
                expect(f).to_be_nil()
                expect(err).to_be(c[3])
            end)
        end
    end)
end)
