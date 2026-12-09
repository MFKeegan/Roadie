-- Builds the note lists both chart formats share (see docs/song-format.md,
-- "Parsed chart"). The format readers turn their files into simple lane
-- notes and markers; this module groups, classifies and times them.

local M = {}

M.DIFFICULTIES = { "easy", "medium", "hard", "expert" }
M.FIVE_FRET_LANES = { "open", "green", "red", "yellow", "blue", "orange" }
M.SIX_FRET_LANES = { "open", "w1", "w2", "w3", "b1", "b2", "b3" }
M.FOUR_LANE_DRUMS = { [0] = "kick", "red", "yellow", "blue", "green" }
M.FIVE_LANE_DRUMS = { [0] = "kick", "red", "yellow", "blue", "orange", "green" }

local DRUM_ORDER = { kick = 0, red = 1, yellow = 2, blue = 3, orange = 4, green = 5 }

local function rank(order)
    local r = {}
    for i, v in ipairs(order) do r[v] = i end
    return r
end

-- Sorts by tick, keeping the input order for equal ticks.
local function stable_by_tick(list)
    local order = {}
    for i, v in ipairs(list) do order[v] = i end
    table.sort(list, function(a, b)
        if a.tick ~= b.tick then return a.tick < b.tick end
        return order[a] < order[b]
    end)
    return list
end

-- Sorted, de-duplicated ticks of a lane note list.
function M.ticks(lane_notes)
    local seen, out = {}, {}
    for _, n in ipairs(lane_notes) do
        if not seen[n.tick] then seen[n.tick] = true out[#out + 1] = n.tick end
    end
    table.sort(out)
    return out
end

-- Calls fn(tick) for each tick in sorted `ticks` that falls in any of the
-- ranges ({ tick, length }). A range covers [tick, tick + length); a
-- zero-length range covers its own tick.
function M.mark(ticks, ranges, fn)
    for _, r in ipairs(ranges) do
        local stop = r.tick + math.max(r.length or 0, 1)
        local lo, hi = 1, #ticks + 1
        while lo < hi do
            local mid = (lo + hi) // 2
            if ticks[mid] < r.tick then lo = mid + 1 else hi = mid end
        end
        while ticks[lo] and ticks[lo] < stop do
            fn(ticks[lo])
            lo = lo + 1
        end
    end
end

-- Phrases (star power, solos, ...): copies each { tick, length, ... } and
-- adds time and end_time, sorted by tick.
function M.phrases(list, timing)
    local out = {}
    for _, p in ipairs(list) do
        local copy = {}
        for k, v in pairs(p) do copy[k] = v end
        copy.length = math.max(p.length or 0, 0)
        copy.time = timing:time(p.tick)
        copy.end_time = timing:time(p.tick + copy.length)
        out[#out + 1] = copy
    end
    return stable_by_tick(out)
end

-- Fret instruments (5-fret and 6-fret).
-- lane_notes: list of { tick, lane, length }.
-- opts: order (lane list), timing, hopo_threshold (ticks), sustain_cutoff
-- (ticks; sustains this short or shorter become 0), flip (set of ticks:
-- .chart's "forced" toggles strum/HOPO), force ({ [tick] = "hopo"|"strum" },
-- .mid's markers), tap (set of ticks), open_ticks (set of ticks whose notes
-- all become one open note).
-- Returns chords: { tick, time, lanes, lengths, length, end_time, type }.
function M.build_fret(lane_notes, opts)
    local lane_rank = rank(opts.order)
    local by_tick, ticks = {}, {}
    for _, n in ipairs(lane_notes) do
        local chord = by_tick[n.tick]
        if not chord then
            chord = { tick = n.tick, lengths = {} }
            by_tick[n.tick] = chord
            ticks[#ticks + 1] = n.tick
        end
        local length = math.max(n.length or 0, 0)
        if opts.sustain_cutoff and length <= opts.sustain_cutoff then length = 0 end
        local lane = opts.open_ticks and opts.open_ticks[n.tick] and "open" or n.lane
        chord.lengths[lane] = math.max(chord.lengths[lane] or 0, length)
    end
    table.sort(ticks)

    local out, prev = {}, nil
    for _, tick in ipairs(ticks) do
        local chord = by_tick[tick]
        local lanes, length = {}, 0
        for lane, len in pairs(chord.lengths) do
            lanes[#lanes + 1] = lane
            if len > length then length = len end
        end
        table.sort(lanes, function(a, b) return lane_rank[a] < lane_rank[b] end)

        -- A single note is a natural HOPO when it comes soon after a note
        -- or chord that doesn't include its fret.
        local hopo = #lanes == 1 and prev ~= nil and tick - prev.tick <= opts.hopo_threshold
            and prev.lengths[lanes[1]] == nil
        if opts.flip and opts.flip[tick] then hopo = not hopo end
        local forced = opts.force and opts.force[tick]
        if forced then hopo = forced == "hopo" end

        local kind = hopo and "hopo" or "strum"
        if opts.tap and opts.tap[tick] then kind = "tap" end

        out[#out + 1] = {
            tick = tick,
            time = opts.timing:time(tick),
            lanes = lanes,
            lengths = chord.lengths,
            length = length,
            end_time = opts.timing:time(tick + length),
            type = kind,
        }
        prev = chord
    end
    return out
end

-- Drums. lane_notes: list of { tick, lane, cymbal, accent, ghost,
-- double_kick }. Notes on the same tick and lane are merged.
-- Returns notes sorted by tick then lane, each with time added.
function M.build_drums(lane_notes, timing)
    local merged, out = {}, {}
    for _, n in ipairs(lane_notes) do
        local key = n.tick .. ":" .. n.lane
        local note = merged[key]
        if not note then
            note = { tick = n.tick, lane = n.lane, time = timing:time(n.tick),
                cymbal = false, accent = false, ghost = false, double_kick = false }
            merged[key] = note
            out[#out + 1] = note
        end
        for _, flag in ipairs({ "cymbal", "accent", "ghost", "double_kick" }) do
            if n[flag] then note[flag] = true end
        end
    end
    table.sort(out, function(a, b)
        if a.tick ~= b.tick then return a.tick < b.tick end
        return DRUM_ORDER[a.lane] < DRUM_ORDER[b.lane]
    end)
    return out
end

-- Sections, lyrics and other text events: { tick, ... } plus time.
function M.timed(list, timing)
    local out = {}
    for _, e in ipairs(list) do
        local copy = {}
        for k, v in pairs(e) do copy[k] = v end
        copy.time = timing:time(e.tick)
        out[#out + 1] = copy
    end
    return stable_by_tick(out)
end

-- Vocal phrases from start/end markers (.chart's phrase_start/phrase_end):
-- markers = list of { tick, kind = "start"|"end" } in order. A start also
-- ends the phrase before it; a phrase still open at the end runs to
-- `last_tick`.
function M.phrases_from_markers(markers, last_tick)
    local out, start = {}, nil
    for _, m in ipairs(markers) do
        if start then out[#out + 1] = { tick = start, length = m.tick - start } start = nil end
        if m.kind == "start" then start = m.tick end
    end
    if start then out[#out + 1] = { tick = start, length = math.max(last_tick - start, 0) } end
    return out
end

-- True if any track difficulty has notes.
function M.has_notes(tracks)
    for _, diffs in pairs(tracks) do
        for _, track in pairs(diffs) do
            if #track.notes > 0 then return true end
        end
    end
    return false
end

return M
