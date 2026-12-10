-- Scans a songs folder and validates each song. See docs/song-format.md.
--
-- `root` is a directory node in the shape UE4SS's IterateGameDirectories()
-- returns: subfolders are keyed by name, and `__files` lists files with
-- `__name` and `__absolute_path`.

local ini = require("roadie.ini")
local chart = require("roadie.chart")
local midchart = require("roadie.midchart")
local notes = require("roadie.notes")

local M = {}

M.CHART_FILES = { "notes.mid", "notes.chart" }
M.AUDIO_EXTENSIONS = { ogg = true, opus = true, wav = true, mp3 = true }
M.STEMS = {
    song = true, guitar = true, bass = true, rhythm = true, keys = true,
    vocals = true, vocals_1 = true, vocals_2 = true,
    drums = true, drums_1 = true, drums_2 = true, drums_3 = true, drums_4 = true,
    crowd = true,
}

local function is_audio(name)
    local stem, ext = name:match("^(.+)%.([%w]+)$")
    return stem ~= nil and M.AUDIO_EXTENSIONS[ext] ~= nil and M.STEMS[stem] ~= nil
end

local function files_by_name(node)
    local map = {}
    for _, f in ipairs(node.__files or {}) do
        map[f.__name:lower()] = f.__absolute_path
    end
    return map
end

local function to_number(v)
    return v and tonumber(v) or nil
end

local function empty(v) return v == nil or v == "" end

-- nil when unset, otherwise true/false.
local function to_bool(v)
    if v == nil or v == "" then return nil end
    v = tostring(v):lower()
    return v == "true" or v == "1" or v == "yes" or v == "on"
end

-- Ticks; song.ini uses -1 and 0 for "default".
local function to_ticks(v)
    local n = to_number(v)
    if n and n > 0 then return n end
    return nil
end

function M.read_file(path)
    local f, err = io.open(path, "rb")
    if not f then return nil, err end
    local data = f:read("a")
    f:close()
    return data
end

-- Song details from notes.chart's [Song] section, shaped like song.ini's.
function M.read_chart_metadata(path)
    local text, err = M.read_file(path)
    if not text then return nil, err end
    local m = chart.read_metadata(text)
    return {
        name = m.name, artist = m.artist, album = m.album, genre = m.genre,
        year = m.year, charter = m.charter, preview_start_time = m.preview_start_ms,
    }
end

-- Returns song table, or nil + reason.
-- parse_ini and read_chart_metadata can be replaced in tests.
function M.read_song(folder_name, node, parse_ini, read_chart_metadata)
    parse_ini = parse_ini or ini.parse_file
    read_chart_metadata = read_chart_metadata or M.read_chart_metadata
    local files = files_by_name(node)

    local ini_path, meta = files["song.ini"], nil
    if ini_path then
        local data, err = parse_ini(ini_path)
        if not data then return nil, "could not read song.ini: " .. tostring(err) end
        meta = data.song
        if not meta then return nil, "song.ini has no [song] section" end
    end

    -- A folder saved from Moonscraper may keep its details only in notes.chart.
    local chart_path = files["notes.chart"]
    if chart_path and (not meta or empty(meta.name) or empty(meta.artist)) then
        local from_chart, err = read_chart_metadata(chart_path)
        if not from_chart and not meta then return nil, "missing song.ini, and could not read notes.chart: " .. tostring(err) end
        meta = meta or {}
        for k, v in pairs(from_chart or {}) do
            if empty(meta[k]) then meta[k] = v end
        end
    end
    if not meta then return nil, "missing song.ini" end
    local source = ini_path and "song.ini" or "notes.chart"
    if empty(meta.name) then return nil, source .. " is missing name" end
    if empty(meta.artist) then return nil, source .. " is missing artist" end

    local chart_file
    for _, name in ipairs(M.CHART_FILES) do
        if files[name] then chart_file = files[name] break end
    end
    if not chart_file then return nil, "missing chart (notes.mid or notes.chart)" end

    local audio, count = {}, 0
    for name, path in pairs(files) do
        if is_audio(name) then
            audio[name:match("^(.+)%.")] = path
            count = count + 1
        end
    end
    if count == 0 then return nil, "no audio files (e.g. song.ogg, guitar.ogg)" end

    return {
        id = folder_name,
        folder = node.__absolute_path,
        name = meta.name,
        artist = meta.artist,
        album = meta.album,
        genre = meta.genre,
        year = to_number(meta.year),
        charter = meta.charter or meta.frets,
        length_ms = to_number(meta.song_length),
        preview_start_ms = to_number(meta.preview_start_time),
        difficulty = {
            guitar = to_number(meta.diff_guitar),
            bass = to_number(meta.diff_bass),
            drums = to_number(meta.diff_drums),
            vocals = to_number(meta.diff_vocals),
        },
        chart = chart_file,
        audio = audio,
        delay_ms = to_number(meta.delay),
        chart_options = {
            hopo_frequency = to_ticks(meta.hopo_frequency),
            eighthnote_hopo = to_bool(meta.eighthnote_hopo),
            sustain_cutoff_threshold = to_ticks(meta.sustain_cutoff_threshold),
            pro_drums = to_bool(meta.pro_drums),
            five_lane_drums = to_bool(meta.five_lane_drums),
        },
    }
end

-- Reads and parses a song's chart (song.chart from read_song). Returns the
-- parsed chart (see docs/song-format.md), or nil + reason.
function M.load_chart(song, read_file)
    read_file = read_file or M.read_file
    local data, err = read_file(song.chart)
    if not data then return nil, "could not read " .. song.chart .. ": " .. tostring(err) end
    local parse = song.chart:lower():match("%.chart$") and chart.parse or midchart.parse
    local parsed, perr = parse(data, song.chart_options)
    if not parsed then return nil, "could not parse " .. song.chart .. ": " .. perr end
    if not notes.has_notes(parsed.tracks) then return nil, "chart has no notes: " .. song.chart end
    if song.delay_ms then parsed.offset_ms = song.delay_ms end
    return parsed
end

-- Song packs nest songs in subfolders (Pack\Tier 1\Song). Deeper than this
-- is almost certainly a wrong folder choice, like a whole drive.
M.MAX_DEPTH = 8

local SONG_FILES = { ["song.ini"] = true, ["notes.chart"] = true, ["notes.mid"] = true }

-- "song": has a song.ini or chart. "audio": only audio, likely a song
-- missing files. nil: nothing song-like (artwork, videos, highways).
local function song_files(node)
    local found = nil
    for _, f in ipairs(node.__files or {}) do
        local name = f.__name:lower()
        if SONG_FILES[name] then return "song" end
        if is_audio(name) then found = "audio" end
    end
    return found
end

local function subfolders(node)
    local out = {}
    for name, child in pairs(node) do
        if type(name) == "string" and type(child) == "table" and name:sub(1, 2) ~= "__" then
            out[#out + 1] = { name = name, node = child }
        end
    end
    return out
end

function M.sort(list)
    table.sort(list, function(a, b)
        if a.artist:lower() ~= b.artist:lower() then return a.artist:lower() < b.artist:lower() end
        if a.name:lower() ~= b.name:lower() then return a.name:lower() < b.name:lower() end
        return a.id < b.id
    end)
    return list
end

-- Returns (songs, problems), each sorted for stable output. A folder with a
-- song.ini or chart is a song; other folders with subfolders are packs,
-- searched in turn. A folder with only audio is reported as a song missing
-- its files; folders with nothing song-like are skipped. Song ids are paths
-- inside root, joined with "/".
function M.scan(root, parse_ini, read_chart_metadata)
    local found, problems = {}, {}
    local function visit(node, prefix, depth)
        for _, sub in ipairs(subfolders(node)) do
            local id = prefix .. sub.name
            local kind = song_files(sub.node)
            if kind ~= "song" and #subfolders(sub.node) > 0 then
                if depth < M.MAX_DEPTH then
                    visit(sub.node, id .. "/", depth + 1)
                else
                    problems[#problems + 1] = { folder = id, reason = "folders nested too deeply (more than " .. M.MAX_DEPTH .. ")" }
                end
            elseif kind then
                -- one bad folder must never break the whole scan
                local ok, song, reason = pcall(M.read_song, id, sub.node, parse_ini, read_chart_metadata)
                if not ok then song, reason = nil, "unexpected error: " .. tostring(song) end
                if song then
                    found[#found + 1] = song
                else
                    problems[#problems + 1] = { folder = id, reason = reason }
                end
            end
        end
    end
    visit(root, "", 1)
    M.sort(found)
    table.sort(problems, function(a, b) return a.folder < b.folder end)
    return found, problems
end

return M
