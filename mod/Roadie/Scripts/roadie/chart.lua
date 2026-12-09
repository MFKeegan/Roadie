-- Reads Moonscraper's .chart format (notes.chart) into a parsed chart.
-- See docs/song-format.md for the result's shape.

local timing = require("roadie.timing")
local notes = require("roadie.notes")

local M = {}

M.DEFAULT_RESOLUTION = 192

M.INSTRUMENTS = {
    Single = "guitar", DoubleGuitar = "guitar_coop", DoubleBass = "bass", DoubleRhythm = "rhythm",
    Keyboard = "keys", Drums = "drums",
    GHLGuitar = "ghl_guitar", GHLBass = "ghl_bass", GHLRhythm = "ghl_rhythm", GHLCoop = "ghl_coop",
}
M.DIFFICULTIES = { Easy = "easy", Medium = "medium", Hard = "hard", Expert = "expert" }

local FIVE_FRET = { [0] = "green", "red", "yellow", "blue", "orange", [7] = "open" }
local SIX_FRET = { [0] = "w1", "w2", "w3", "b1", "b2", [7] = "open", [8] = "b3" }
local FORCED, TAP = 5, 6

local function unquote(s)
    return s:match('^"(.*)"$') or s
end

-- Some older editors save UTF-16 (with a byte order mark). Converts it to
-- UTF-8; other text is returned unchanged.
function M.to_utf8(text)
    local first, second = text:byte(1, 2)
    local big
    if first == 0xFF and second == 0xFE then big = false
    elseif first == 0xFE and second == 0xFF then big = true
    else return text end
    local fmt = big and ">I2" or "<I2"
    local out, pos, n = {}, 3, #text
    while pos + 1 <= n do
        local unit = string.unpack(fmt, text, pos)
        pos = pos + 2
        if unit >= 0xD800 and unit <= 0xDBFF and pos + 1 <= n then
            local low = string.unpack(fmt, text, pos)
            if low >= 0xDC00 and low <= 0xDFFF then
                unit = 0x10000 + ((unit - 0xD800) << 10) + (low - 0xDC00)
                pos = pos + 2
            end
        end
        -- unpaired surrogates become U+FFFD
        if unit >= 0xD800 and unit <= 0xDFFF then unit = 0xFFFD end
        out[#out + 1] = utf8.char(unit)
    end
    return table.concat(out)
end

-- Splits the file into { name, lines } sections. Lines are trimmed; blank
-- lines and braces are dropped. With `only`, stops after that section.
local function split(text, only)
    text = M.to_utf8(text):gsub("^\239\187\191", "")
    local out, current = {}, nil
    for line in text:gmatch("[^\r\n]+") do
        local header = line:match("^%s*%[(.-)%]%s*$")
        if header then
            if only and current and current.name == only then break end
            current = { name = header, lines = {} }
            out[#out + 1] = current
        elseif current then
            local s = line:match("^%s*(.-)%s*$")
            if s ~= "" and s ~= "{" and s ~= "}" then current.lines[#current.lines + 1] = s end
        end
    end
    return out
end

local function find(sections, name)
    for _, s in ipairs(sections) do
        if s.name == name then return s end
    end
    return nil
end

local function nonempty(s)
    if s and s ~= "" then return s end
    return nil
end

-- [Song] section: song details plus Resolution and Offset.
local function song_info(section)
    local raw = {}
    for _, line in ipairs(section and section.lines or {}) do
        local key, value = line:match("^([^=]-)%s*=%s*(.*)$")
        if key then raw[key:lower()] = unquote(value) end
    end
    local function ms(v)
        local n = tonumber(v)
        return n and n * 1000 or nil
    end
    return {
        name = nonempty(raw.name),
        artist = nonempty(raw.artist),
        album = nonempty(raw.album),
        genre = nonempty(raw.genre),
        -- Moonscraper writes Year as ", 2026"
        year = tonumber((raw.year or ""):match("%d+") or ""),
        charter = nonempty(raw.charter),
        difficulty = tonumber(raw.difficulty or ""),
        preview_start_ms = ms(raw.previewstart),
        preview_end_ms = ms(raw.previewend),
        offset_ms = ms(raw.offset),
        resolution = raw.resolution,
    }
end

-- Song details from a .chart's [Song] section, without reading the notes.
function M.read_metadata(text)
    local meta = song_info(find(split(text, "Song"), "Song"))
    meta.resolution = nil
    return meta
end

-- "<tick> = <type> <rest>" lines of a section.
local function entries(section)
    local out = {}
    for _, line in ipairs(section and section.lines or {}) do
        local tick, kind, rest = line:match("^(%d+)%s*=%s*(%a+)%s*(.-)$")
        if tick then out[#out + 1] = { tick = tonumber(tick), kind = kind, rest = rest } end
    end
    return out
end

local function sync_track(section)
    local tempos, signatures = {}, {}
    for _, e in ipairs(entries(section)) do
        if e.kind == "B" then
            local value = tonumber(e.rest:match("^(%d+)") or "")
            if value and value > 0 then tempos[#tempos + 1] = { tick = e.tick, bpm = value / 1000 } end
        elseif e.kind == "TS" then
            local num, exp = e.rest:match("^(%d+)%s*(%d*)")
            if num and tonumber(num) > 0 then
                exp = tonumber(exp) or 2
                if exp <= 6 then
                    signatures[#signatures + 1] = { tick = e.tick, numerator = tonumber(num), denominator = 1 << exp }
                end
            end
        end
    end
    return tempos, signatures
end

-- [Events]: sections, lyrics and vocal phrases, and other global events.
local function global_events(section)
    local sections, lyrics, markers, other = {}, {}, {}, {}
    for _, e in ipairs(entries(section)) do
        if e.kind == "E" then
            local text = unquote(e.rest)
            local name = text:match("^section%s+(.+)$")
            local lyric = text:match("^lyric%s+(.*)$")
            if name then
                sections[#sections + 1] = { tick = e.tick, name = name }
            elseif lyric then
                lyrics[#lyrics + 1] = { tick = e.tick, text = lyric }
            elseif text == "phrase_start" then
                markers[#markers + 1] = { tick = e.tick, kind = "start" }
            elseif text == "phrase_end" then
                markers[#markers + 1] = { tick = e.tick, kind = "end" }
            else
                other[#other + 1] = { tick = e.tick, text = text }
            end
        end
    end
    return sections, lyrics, markers, other
end

-- Notes, specials and local events of one instrument section.
local function raw_track(section)
    local raw = { notes = {}, specials = {}, events = {} }
    for _, e in ipairs(entries(section)) do
        if e.kind == "N" or e.kind == "S" then
            local a, b = e.rest:match("^(%d+)%s+(%d+)")
            if a then
                local list = e.kind == "N" and raw.notes or raw.specials
                list[#list + 1] = { tick = e.tick, n = tonumber(a), length = tonumber(b) }
            end
        elseif e.kind == "E" then
            raw.events[#raw.events + 1] = { tick = e.tick, text = unquote(e.rest) }
        end
    end
    return raw
end

local function specials(raw, n)
    local out = {}
    for _, s in ipairs(raw.specials) do
        if s.n == n then out[#out + 1] = { tick = s.tick, length = s.length } end
    end
    return out
end

local function solos(raw)
    local out, start = {}, nil
    for _, e in ipairs(raw.events) do
        if e.text == "solo" then
            start = e.tick
        elseif e.text == "soloend" and start then
            out[#out + 1] = { tick = start, length = e.tick - start }
            start = nil
        end
    end
    return out
end

local function fret_notes(raw, six_fret, t, opts)
    local lanes = six_fret and SIX_FRET or FIVE_FRET
    local lane_notes, flip, tap = {}, {}, {}
    for _, n in ipairs(raw.notes) do
        if lanes[n.n] then
            lane_notes[#lane_notes + 1] = { tick = n.tick, lane = lanes[n.n], length = n.length }
        elseif n.n == FORCED then
            flip[n.tick] = true
        elseif n.n == TAP then
            tap[n.tick] = true
        end
    end
    return notes.build_fret(lane_notes, {
        order = six_fret and notes.SIX_FRET_LANES or notes.FIVE_FRET_LANES,
        timing = t,
        hopo_threshold = opts.hopo_threshold,
        sustain_cutoff = opts.sustain_cutoff_threshold,
        flip = flip,
        tap = tap,
    })
end

-- Drum note numbers: 0-5 lanes, 32 double kick, 34-38 accents and 40-44
-- ghosts (lanes 1-5), 66-68 cymbal markers (yellow, blue, 4-lane green).
local function drum_notes(raw, t, opts)
    local five_lane, pro = opts.five_lane_drums, opts.pro_drums
    for _, n in ipairs(raw.notes) do
        if n.n == 5 and five_lane == nil then five_lane = true end
        if n.n >= 66 and n.n <= 68 and pro == nil then pro = true end
    end
    five_lane, pro = five_lane == true, pro == true and five_lane ~= true

    local flags = {}
    local function flag(tick, lane, name)
        local key = tick .. ":" .. lane
        flags[key] = flags[key] or {}
        flags[key][name] = true
    end
    for _, n in ipairs(raw.notes) do
        if n.n >= 34 and n.n <= 38 then flag(n.tick, n.n - 33, "accent")
        elseif n.n >= 40 and n.n <= 44 then flag(n.tick, n.n - 39, "ghost")
        elseif n.n >= 66 and n.n <= 68 then flag(n.tick, n.n - 64, "cymbal") end
    end

    local names = five_lane and notes.FIVE_LANE_DRUMS or notes.FOUR_LANE_DRUMS
    local lane_notes = {}
    for _, n in ipairs(raw.notes) do
        local index = n.n == 32 and 0 or n.n
        local lane = names[index]
        if lane then
            local f = flags[n.tick .. ":" .. index] or {}
            local cymbal
            if five_lane then cymbal = lane == "yellow" or lane == "orange"
            else cymbal = pro and f.cymbal == true end
            lane_notes[#lane_notes + 1] = {
                tick = n.tick, lane = lane, cymbal = cymbal,
                accent = f.accent, ghost = f.ghost, double_kick = n.n == 32,
            }
        end
    end
    return notes.build_drums(lane_notes, t), five_lane, pro
end

local function last_tick(sections)
    local last = 0
    for _, s in ipairs(sections) do
        for _, e in ipairs(entries(s)) do
            if e.tick > last then last = e.tick end
        end
    end
    return last
end

-- Parses .chart text. opts (all optional, usually from song.ini):
-- hopo_frequency, eighthnote_hopo, sustain_cutoff_threshold, pro_drums,
-- five_lane_drums. Returns the parsed chart, or nil + reason.
function M.parse(text, opts)
    opts = opts or {}
    local sections = split(text)
    local song = find(sections, "Song")
    local info = song_info(song)

    local resolution = M.DEFAULT_RESOLUTION
    if info.resolution then
        resolution = tonumber(info.resolution)
        if not resolution or resolution <= 0 or resolution % 1 ~= 0 then
            return nil, "invalid Resolution: " .. info.resolution
        end
    end
    info.resolution = nil

    local tempos, signatures = sync_track(find(sections, "SyncTrack"))
    local t = timing.new(resolution, tempos)

    local fret_opts = {
        hopo_threshold = opts.hopo_frequency or (opts.eighthnote_hopo and resolution / 2) or resolution * 65 / 192,
        sustain_cutoff_threshold = opts.sustain_cutoff_threshold,
    }

    local tracks = {}
    for _, s in ipairs(sections) do
        local diff_name, inst_name = s.name:match("^(%u%l+)(.+)$")
        local diff, inst = M.DIFFICULTIES[diff_name], M.INSTRUMENTS[inst_name]
        if diff and inst then
            local raw = raw_track(s)
            local track = {
                star_power = notes.phrases(specials(raw, 2), t),
                solos = notes.phrases(solos(raw), t),
            }
            if inst == "drums" then
                track.notes, track.five_lane, track.pro = drum_notes(raw, t, opts)
                track.fills = notes.phrases(specials(raw, 64), t)
                local rolls = specials(raw, 65)
                for _, r in ipairs(specials(raw, 66)) do r.double = true rolls[#rolls + 1] = r end
                track.rolls = notes.phrases(rolls, t)
            else
                track.notes = fret_notes(raw, inst:sub(1, 4) == "ghl_", t, fret_opts)
            end
            if #track.notes > 0 then
                tracks[inst] = tracks[inst] or {}
                tracks[inst][diff] = track
            end
        end
    end

    local section_list, lyrics, markers, other = global_events(find(sections, "Events"))
    local vocals
    if #lyrics > 0 then
        vocals = {
            notes = {},
            lyrics = notes.timed(lyrics, t),
            phrases = notes.phrases(notes.phrases_from_markers(markers, last_tick(sections)), t),
        }
    end

    return {
        format = "chart",
        resolution = resolution,
        metadata = info,
        offset_ms = info.offset_ms or 0,
        tempos = t.tempos,
        time_signatures = t:time_signatures(signatures),
        sections = notes.timed(section_list, t),
        events = notes.timed(other, t),
        tracks = tracks,
        vocals = vocals,
    }
end

return M
