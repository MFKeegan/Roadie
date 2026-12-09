-- Reads notes.mid (Rock Band / Clone Hero layout) into a parsed chart, the
-- same shape roadie.chart returns. See docs/song-format.md.

local midi = require("roadie.midi")
local timing = require("roadie.timing")
local notes = require("roadie.notes")

local M = {}

M.TRACKS = {
    ["PART GUITAR"] = "guitar", ["T1 GEMS"] = "guitar", ["PART GUITAR COOP"] = "guitar_coop",
    ["PART BASS"] = "bass", ["PART RHYTHM"] = "rhythm", ["PART KEYS"] = "keys",
    ["PART DRUMS"] = "drums", ["PART DRUM"] = "drums",
    ["PART GUITAR GHL"] = "ghl_guitar", ["PART BASS GHL"] = "ghl_bass",
    ["PART RHYTHM GHL"] = "ghl_rhythm", ["PART GUITAR COOP GHL"] = "ghl_coop",
    ["PART VOCALS"] = "vocals", ["EVENTS"] = "events",
}

-- Lowest note of each difficulty.
local FIVE_FRET_BASE = { easy = 60, medium = 72, hard = 84, expert = 96 }
local SIX_FRET_BASE = { easy = 58, medium = 70, hard = 82, expert = 94 }
local DRUM_BASE = FIVE_FRET_BASE

local FIVE_FRET = { [-1] = "open", [0] = "green", "red", "yellow", "blue", "orange" }
local SIX_FRET = { [0] = "open", "w1", "w2", "w3", "b1", "b2", "b3" }

local SOLO, TAP, STAR_POWER = 103, 104, 116
local VOCAL_PHRASES = { [105] = true, [106] = true }
local TOMS = { [110] = "yellow", [111] = "blue", [112] = "green" }
local DOUBLE_KICK = 95
local FILL_FIRST, FILL_LAST, ROLL, DOUBLE_ROLL = 120, 124, 126, 127

-- Phase Shift sysex: "PS\0" 0 <difficulty> <type> <on/off> 0xF7.
local SYSEX_DIFFICULTY = { [0] = "easy", "medium", "hard", "expert", [0xFF] = "all" }
local SYSEX_OPEN, SYSEX_TAP = 1, 4

-- Notes as { tick, note, length, velocity }: note-on paired with the next
-- note-off of the same number. A note never turned off gets length 0.
local function paired_notes(track)
    local open, out = {}, {}
    for _, e in ipairs(track.events) do
        if e.type == "note" then
            local queue = open[e.note]
            if e.on then
                if not queue then queue = {} open[e.note] = queue end
                queue[#queue + 1] = e
            elseif queue and #queue > 0 then
                local on = table.remove(queue, 1)
                out[#out + 1] = { tick = on.tick, note = e.note, length = e.tick - on.tick, velocity = on.velocity }
            end
        end
    end
    for note, queue in pairs(open) do
        for _, on in ipairs(queue) do out[#out + 1] = { tick = on.tick, note = note, length = 0, velocity = on.velocity } end
    end
    table.sort(out, function(a, b)
        if a.tick ~= b.tick then return a.tick < b.tick end
        return a.note < b.note
    end)
    return out
end

-- Text, lyric and other text-like meta events as { tick, text }.
local function texts(track)
    local out = {}
    for _, e in ipairs(track.events) do
        if e.type == "meta" and e.meta >= 0x01 and e.meta <= 0x07 and e.meta ~= midi.META.TRACK_NAME then
            out[#out + 1] = { tick = e.tick, text = e.data, lyric = e.meta == midi.META.LYRIC }
        end
    end
    return out
end

local function has_text(track_texts, wanted)
    for _, t in ipairs(track_texts) do
        if t.text == wanted or t.text == "[" .. wanted .. "]" then return true end
    end
    return false
end

-- Phase Shift sysex ranges: result[difficulty][type] = list of { tick, length }.
local function sysex_ranges(track)
    local out, starts = {}, {}
    for _, e in ipairs(track.events) do
        if e.type == "sysex" and #e.data >= 7 and e.data:sub(1, 4) == "PS\0\0" then
            local diff = SYSEX_DIFFICULTY[e.data:byte(5)]
            local kind, on = e.data:byte(6), e.data:byte(7)
            if diff then
                local key = diff .. ":" .. kind
                if on ~= 0 then
                    starts[key] = starts[key] or e.tick
                elseif starts[key] then
                    out[diff] = out[diff] or {}
                    out[diff][kind] = out[diff][kind] or {}
                    table.insert(out[diff][kind], { tick = starts[key], length = e.tick - starts[key] })
                    starts[key] = nil
                end
            end
        end
    end
    return out
end

local function sysex_for(ranges, diff, kind)
    local out = {}
    for _, d in ipairs({ diff, "all" }) do
        for _, r in ipairs(ranges[d] and ranges[d][kind] or {}) do out[#out + 1] = r end
    end
    return out
end

local function phrases_of(paired, wanted)
    local out, seen = {}, {}
    for _, n in ipairs(paired) do
        if wanted(n.note) and not seen[n.tick] then
            seen[n.tick] = true
            out[#out + 1] = { tick = n.tick, length = n.length, double = n.note == DOUBLE_ROLL or nil }
        end
    end
    return out
end

local function is(note) return function(n) return n == note end end

local function fret_difficulty(ctx, diff, six_fret)
    local base = (six_fret and SIX_FRET_BASE or FIVE_FRET_BASE)[diff]
    local lanes = six_fret and SIX_FRET or FIVE_FRET
    local force_hopo, force_strum = six_fret and 7 or 5, six_fret and 8 or 6
    local lane_notes, hopo_ranges, strum_ranges = {}, {}, {}
    for _, n in ipairs(ctx.paired) do
        local offset = n.note - base
        local lane = lanes[offset]
        if lane == "open" and not six_fret and not ctx.enhanced_opens then lane = nil end
        if lane then
            lane_notes[#lane_notes + 1] = { tick = n.tick, lane = lane, length = n.length }
        elseif offset == force_hopo then
            hopo_ranges[#hopo_ranges + 1] = n
        elseif offset == force_strum then
            strum_ranges[#strum_ranges + 1] = n
        end
    end

    local ticks = notes.ticks(lane_notes)
    local force, tap, open = {}, {}, {}
    notes.mark(ticks, hopo_ranges, function(t) force[t] = "hopo" end)
    notes.mark(ticks, strum_ranges, function(t) force[t] = "strum" end)
    notes.mark(ticks, ctx.taps, function(t) tap[t] = true end)
    notes.mark(ticks, sysex_for(ctx.sysex, diff, SYSEX_TAP), function(t) tap[t] = true end)
    notes.mark(ticks, sysex_for(ctx.sysex, diff, SYSEX_OPEN), function(t) open[t] = true end)

    return notes.build_fret(lane_notes, {
        order = six_fret and notes.SIX_FRET_LANES or notes.FIVE_FRET_LANES,
        timing = ctx.timing,
        hopo_threshold = ctx.hopo_threshold,
        sustain_cutoff = ctx.sustain_cutoff,
        force = force,
        tap = tap,
        open_ticks = open,
    })
end

local function drum_difficulty(ctx, diff)
    local base = DRUM_BASE[diff]
    local names = ctx.five_lane and notes.FIVE_LANE_DRUMS or notes.FOUR_LANE_DRUMS
    local lane_notes, by_lane = {}, {}
    for _, n in ipairs(ctx.paired) do
        local index = n.note - base
        local double = diff == "expert" and n.note == DOUBLE_KICK
        if double then index = 0 end
        local lane = index >= 0 and names[index]
        if lane then
            local note = {
                tick = n.tick, lane = lane, double_kick = double,
                accent = ctx.dynamics and lane ~= "kick" and n.velocity == 127,
                ghost = ctx.dynamics and lane ~= "kick" and n.velocity == 1,
            }
            lane_notes[#lane_notes + 1] = note
            by_lane[lane] = by_lane[lane] or {}
            table.insert(by_lane[lane], note)
        end
    end

    -- Pro drums: yellow, blue and green are cymbals unless a tom marker covers them.
    local toms = {}
    for lane, list in pairs(by_lane) do
        toms[lane] = {}
        notes.mark(notes.ticks(list), ctx.toms[lane] or {}, function(t) toms[lane][t] = true end)
    end
    for _, n in ipairs(lane_notes) do
        if ctx.five_lane then
            n.cymbal = n.lane == "yellow" or n.lane == "orange"
        else
            n.cymbal = ctx.pro and (n.lane == "yellow" or n.lane == "blue" or n.lane == "green") and not toms[n.lane][n.tick]
        end
    end
    return notes.build_drums(lane_notes, ctx.timing)
end

local function instrument(track, inst, t, opts, resolution)
    local ctx = {
        paired = paired_notes(track),
        timing = t,
        sysex = sysex_ranges(track),
        hopo_threshold = opts.hopo_frequency or (opts.eighthnote_hopo and resolution / 2) or resolution * 170 / 480,
        sustain_cutoff = opts.sustain_cutoff_threshold or resolution / 3,
    }
    local track_texts = texts(track)
    ctx.enhanced_opens = has_text(track_texts, "ENHANCED_OPENS")
    ctx.dynamics = has_text(track_texts, "ENABLE_CHART_DYNAMICS")
    ctx.taps = phrases_of(ctx.paired, is(TAP))

    local shared = {
        star_power = notes.phrases(phrases_of(ctx.paired, is(STAR_POWER)), t),
        solos = notes.phrases(phrases_of(ctx.paired, is(SOLO)), t),
    }

    if inst == "drums" then
        ctx.five_lane = opts.five_lane_drums
        if ctx.five_lane == nil then
            ctx.five_lane = false
            for _, n in ipairs(ctx.paired) do
                for _, base in pairs(DRUM_BASE) do
                    if n.note == base + 5 then ctx.five_lane = true end
                end
            end
        end
        -- .mid drum charts are pro unless song.ini says pro_drums = False
        ctx.pro = opts.pro_drums ~= false and not ctx.five_lane
        ctx.toms = {}
        for note, lane in pairs(TOMS) do ctx.toms[lane] = phrases_of(ctx.paired, is(note)) end
        shared.fills = notes.phrases(phrases_of(ctx.paired, function(n) return n >= FILL_FIRST and n <= FILL_LAST end), t)
        shared.rolls = notes.phrases(phrases_of(ctx.paired, function(n) return n == ROLL or n == DOUBLE_ROLL end), t)
    end

    local out = {}
    for _, diff in ipairs(notes.DIFFICULTIES) do
        local list
        if inst == "drums" then
            list = drum_difficulty(ctx, diff)
        else
            list = fret_difficulty(ctx, diff, inst:sub(1, 4) == "ghl_")
        end
        if #list > 0 then
            local track_out = { notes = list }
            for k, v in pairs(shared) do track_out[k] = v end
            if inst == "drums" then track_out.five_lane, track_out.pro = ctx.five_lane, ctx.pro end
            out[diff] = track_out
        end
    end
    return out
end

local function vocals(track, t)
    local paired = paired_notes(track)
    local lyrics, by_tick = {}, {}
    for _, e in ipairs(texts(track)) do
        if not e.text:match("^%[.*%]$") then
            lyrics[#lyrics + 1] = { tick = e.tick, text = e.text }
            by_tick[e.tick] = by_tick[e.tick] or e.text
        end
    end
    local sung = {}
    for _, n in ipairs(paired) do
        if n.note >= 36 and n.note <= 84 then
            sung[#sung + 1] = { tick = n.tick, length = n.length, pitch = n.note, lyric = by_tick[n.tick] }
        end
    end
    local timed = notes.phrases(sung, t)
    if #timed == 0 and #lyrics == 0 then return nil end
    return {
        notes = timed,
        lyrics = notes.timed(lyrics, t),
        phrases = notes.phrases(phrases_of(paired, function(n) return VOCAL_PHRASES[n] end), t),
    }
end

local function global_events(track)
    local sections, other = {}, {}
    for _, e in ipairs(texts(track)) do
        local text = e.text:match("^%[(.*)%]$") or e.text
        local name = text:match("^section[%s_]+(.+)$") or text:match("^prc_(.+)$")
        if name then
            sections[#sections + 1] = { tick = e.tick, name = name }
        else
            other[#other + 1] = { tick = e.tick, text = text }
        end
    end
    return sections, other
end

-- Parses notes.mid bytes. opts as for roadie.chart.parse. Returns the
-- parsed chart, or nil + reason.
function M.parse(data, opts)
    opts = opts or {}
    local file, err = midi.parse(data)
    if not file then return nil, err end
    if #file.tracks == 0 then return nil, "MIDI file has no tracks" end
    local resolution = file.division

    -- Tempo and time signatures come from the first track.
    local tempos, signatures = {}, {}
    for _, e in ipairs(file.tracks[1].events) do
        if e.type == "meta" and e.meta == midi.META.TEMPO and #e.data == 3 then
            local us = string.unpack(">I3", e.data)
            if us > 0 then tempos[#tempos + 1] = { tick = e.tick, bpm = 60000000 / us } end
        elseif e.type == "meta" and e.meta == midi.META.TIME_SIGNATURE and #e.data >= 2 then
            local num, exp = e.data:byte(1, 2)
            if num > 0 and exp <= 6 then
                signatures[#signatures + 1] = { tick = e.tick, numerator = num, denominator = 1 << exp }
            end
        end
    end
    local t = timing.new(resolution, tempos)

    local tracks, seen, vocal_part = {}, {}, nil
    local section_list, other = {}, {}
    for _, track in ipairs(file.tracks) do
        local kind = M.TRACKS[(track.name or ""):upper():match("^%s*(.-)%s*$")]
        if kind and not seen[kind] then
            seen[kind] = true
            if kind == "events" then
                section_list, other = global_events(track)
            elseif kind == "vocals" then
                vocal_part = vocals(track, t)
            else
                local diffs = instrument(track, kind, t, opts, resolution)
                if next(diffs) then tracks[kind] = diffs end
            end
        end
    end

    return {
        format = "mid",
        resolution = resolution,
        metadata = {},
        offset_ms = 0,
        tempos = t.tempos,
        time_signatures = t:time_signatures(signatures),
        sections = notes.timed(section_list, t),
        events = notes.timed(other, t),
        tracks = tracks,
        vocals = vocal_part,
    }
end

return M
