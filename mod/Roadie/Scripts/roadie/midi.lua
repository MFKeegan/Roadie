-- Standard MIDI File reader (formats 0, 1 and 2, ticks-per-beat timing).
-- Returns raw events; roadie.midchart gives them meaning.

local M = {}

M.META = { TEXT = 0x01, TRACK_NAME = 0x03, LYRIC = 0x05, END_OF_TRACK = 0x2F, TEMPO = 0x51, TIME_SIGNATURE = 0x58 }

-- Variable-length quantity at `pos`; returns value, next pos (nil if bad).
local function vlq(data, pos, stop)
    local value = 0
    for _ = 1, 4 do
        if pos > stop then return nil end
        local b = data:byte(pos)
        pos = pos + 1
        value = (value << 7) | (b & 0x7F)
        if b < 0x80 then return value, pos end
    end
    return nil
end

-- Reads a length-prefixed body (meta and sysex events).
local function body(data, pos, stop)
    local len
    len, pos = vlq(data, pos, stop)
    if not len or pos + len - 1 > stop then return nil end
    return data:sub(pos, pos + len - 1), pos + len
end

-- One MTrk chunk's bytes [pos, stop]. Events:
--   { tick, type = "note", on, note, velocity, channel }   (on is false for
--     note-off and for note-on with velocity 0)
--   { tick, type = "meta", meta, data }
--   { tick, type = "sysex", data }
-- Other channel messages are skipped.
local function read_track(data, pos, stop)
    local events, tick, status, name = {}, 0, nil, nil
    while pos <= stop do
        local delta
        delta, pos = vlq(data, pos, stop)
        if not delta then return nil, "bad delta time" end
        tick = tick + delta
        if pos > stop then return nil, "truncated event" end
        local b = data:byte(pos)

        if b == 0xFF then
            if pos + 1 > stop then return nil, "truncated meta event" end
            local meta = data:byte(pos + 1)
            local text
            text, pos = body(data, pos + 2, stop)
            if not text then return nil, "truncated meta event" end
            if meta == M.META.END_OF_TRACK then break end
            if meta == M.META.TRACK_NAME and not name then name = text end
            events[#events + 1] = { tick = tick, type = "meta", meta = meta, data = text }
        elseif b == 0xF0 or b == 0xF7 then
            local text
            text, pos = body(data, pos + 1, stop)
            if not text then return nil, "truncated sysex event" end
            events[#events + 1] = { tick = tick, type = "sysex", data = text }
        elseif b > 0xF0 then
            return nil, string.format("unsupported event 0x%02X", b)
        else
            if b >= 0x80 then
                status = b
                pos = pos + 1
            elseif not status then
                return nil, "data byte without a status byte"
            end
            local kind = status & 0xF0
            local size = (kind == 0xC0 or kind == 0xD0) and 1 or 2
            if pos + size - 1 > stop then return nil, "truncated channel event" end
            local d1, d2 = data:byte(pos, pos + size - 1)
            pos = pos + size
            if kind == 0x80 or kind == 0x90 then
                events[#events + 1] = {
                    tick = tick, type = "note", on = kind == 0x90 and d2 > 0,
                    note = d1, velocity = d2, channel = status & 0x0F,
                }
            end
        end
    end
    return { name = name, events = events }
end

-- Parses a whole file. Returns { format, division, tracks = { { name,
-- events } } }, or nil + reason.
function M.parse(data)
    if #data < 14 or data:sub(1, 4) ~= "MThd" then return nil, "not a MIDI file" end
    local header_len = string.unpack(">I4", data, 5)
    if header_len < 6 or 8 + header_len > #data then return nil, "not a MIDI file" end
    local format, _, division = string.unpack(">I2I2I2", data, 9)
    if division >= 0x8000 then return nil, "SMPTE timing is not supported" end
    if division == 0 then return nil, "invalid timing division 0" end

    local tracks, pos = {}, 9 + header_len
    while pos + 7 <= #data do
        local id, len = data:sub(pos, pos + 3), string.unpack(">I4", data, pos + 4)
        local start, stop = pos + 8, pos + 7 + len
        if stop > #data then return nil, "truncated MIDI file" end
        if id == "MTrk" then
            local track, err = read_track(data, start, stop)
            if not track then return nil, err .. " in track " .. (#tracks + 1) end
            tracks[#tracks + 1] = track
        end
        pos = stop + 1
    end
    return { format = format, division = division, tracks = tracks }
end

return M
