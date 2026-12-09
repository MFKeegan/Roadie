-- Builds Standard MIDI Files for tests.
--
-- A track is a list of events:
--   { tick, "name", text }             track name
--   { tick, "text", text }             text event
--   { tick, "lyric", text }            lyric event
--   { tick, "tempo", bpm }
--   { tick, "ts", numerator, denominator_power }
--   { tick, "note", note, length, velocity }   note-on plus note-off
--   { tick, "on", note, velocity } / { tick, "off", note }
--   { tick, "sysex", data }            data after F0, including the final F7
--   { tick, "ps", difficulty, type, on }       Phase Shift sysex
--   { tick, "raw", bytes }             bytes written after the delta time

local W = {}

function W.vlq(n)
    local bytes = { n & 0x7F }
    n = n >> 7
    while n > 0 do
        table.insert(bytes, 1, (n & 0x7F) | 0x80)
        n = n >> 7
    end
    return string.char(table.unpack(bytes))
end

local function meta(kind, data)
    return "\255" .. string.char(kind) .. W.vlq(#data) .. data
end

function W.ps(difficulty, kind, on)
    return "PS\0\0" .. string.char(difficulty, kind, on and 1 or 0) .. "\247"
end

-- Event bytes (without delta) and a sort priority for events on one tick:
-- note-offs first, then everything else, then note-ons.
local function expand(e, out)
    local tick, kind = e[1], e[2]
    local function add(prio, bytes) out[#out + 1] = { tick = tick, prio = prio, bytes = bytes, seq = #out } end
    if kind == "name" then add(1, meta(0x03, e[3]))
    elseif kind == "text" then add(1, meta(0x01, e[3]))
    elseif kind == "lyric" then add(1, meta(0x05, e[3]))
    elseif kind == "tempo" then add(1, meta(0x51, string.pack(">I3", math.floor(60000000 / e[3] + 0.5))))
    elseif kind == "ts" then add(1, meta(0x58, string.char(e[3], e[4], 24, 8)))
    elseif kind == "sysex" then add(1, "\240" .. W.vlq(#e[3]) .. e[3])
    elseif kind == "ps" then local d = W.ps(e[3], e[4], e[5]) add(1, "\240" .. W.vlq(#d) .. d)
    elseif kind == "raw" then add(1, e[3])
    elseif kind == "on" then add(2, string.char(0x90, e[3], e[4] or 100))
    elseif kind == "off" then add(0, string.char(0x80, e[3], 0))
    elseif kind == "note" then
        add(2, string.char(0x90, e[3], e[5] or 100))
        out[#out + 1] = { tick = tick + (e[4] or 0), prio = 0, bytes = string.char(0x80, e[3], 0), seq = #out }
        -- zero-length notes: keep the off after the on
        if (e[4] or 0) == 0 then out[#out].prio = 3 end
    else
        error("unknown event kind " .. tostring(kind))
    end
end

function W.track(events)
    local list = {}
    for _, e in ipairs(events) do expand(e, list) end
    table.sort(list, function(a, b)
        if a.tick ~= b.tick then return a.tick < b.tick end
        if a.prio ~= b.prio then return a.prio < b.prio end
        return a.seq < b.seq
    end)
    local parts, last = {}, 0
    for _, e in ipairs(list) do
        parts[#parts + 1] = W.vlq(e.tick - last) .. e.bytes
        last = e.tick
    end
    parts[#parts + 1] = "\0\255\47\0" -- end of track
    local body = table.concat(parts)
    return "MTrk" .. string.pack(">I4", #body) .. body
end

-- tracks: list of event lists. opts: division (default 480), format (default 1).
function W.file(tracks, opts)
    opts = opts or {}
    local chunks = { "MThd" .. string.pack(">I4I2I2I2", 6, opts.format or 1, #tracks, opts.division or 480) }
    for _, t in ipairs(tracks) do chunks[#chunks + 1] = W.track(t) end
    return table.concat(chunks)
end

return W
