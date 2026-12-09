-- Scans a songs folder and validates each song. See docs/song-format.md.
--
-- `root` is a directory node in the shape UE4SS's IterateGameDirectories()
-- returns: subfolders are keyed by name, and `__files` lists files with
-- `__name` and `__absolute_path`.

local ini = require("roadie.ini")

local M = {}

M.CHART_FILES = { "notes.mid", "notes.chart" }
M.AUDIO_EXTENSIONS = { ogg = true, opus = true, wav = true, mp3 = true }
M.STEMS = {
    song = true, guitar = true, bass = true, rhythm = true, keys = true,
    vocals = true, vocals_1 = true, vocals_2 = true,
    drums = true, drums_1 = true, drums_2 = true, drums_3 = true, drums_4 = true,
    crowd = true,
}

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

-- Returns song table, or nil + reason.
function M.read_song(folder_name, node, parse_ini)
    parse_ini = parse_ini or ini.parse_file
    local files = files_by_name(node)

    local ini_path = files["song.ini"]
    if not ini_path then return nil, "missing song.ini" end
    local data, err = parse_ini(ini_path)
    if not data then return nil, "could not read song.ini: " .. tostring(err) end
    local meta = data.song
    if not meta then return nil, "song.ini has no [song] section" end
    if not meta.name or meta.name == "" then return nil, "song.ini is missing name" end
    if not meta.artist or meta.artist == "" then return nil, "song.ini is missing artist" end

    local chart
    for _, name in ipairs(M.CHART_FILES) do
        if files[name] then chart = files[name] break end
    end
    if not chart then return nil, "missing chart (notes.mid or notes.chart)" end

    local audio, count = {}, 0
    for name, path in pairs(files) do
        local stem, ext = name:match("^(.+)%.([%w]+)$")
        if stem and M.AUDIO_EXTENSIONS[ext] and M.STEMS[stem] then
            audio[stem] = path
            count = count + 1
        end
    end
    if count == 0 then return nil, "no audio files (e.g. song.ogg, guitar.ogg)" end

    return {
        id = folder_name,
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
        chart = chart,
        audio = audio,
    }
end

-- Returns (songs, problems), each sorted for stable output.
function M.scan(root, parse_ini)
    local found, problems = {}, {}
    for name, node in pairs(root) do
        if type(node) == "table" and name:sub(1, 2) ~= "__" then
            -- one bad folder must never break the whole scan
            local ok, song, reason = pcall(M.read_song, name, node, parse_ini)
            if not ok then song, reason = nil, "unexpected error: " .. tostring(song) end
            if song then
                found[#found + 1] = song
            else
                problems[#problems + 1] = { folder = name, reason = reason }
            end
        end
    end
    table.sort(found, function(a, b)
        if a.artist:lower() ~= b.artist:lower() then return a.artist:lower() < b.artist:lower() end
        return a.name:lower() < b.name:lower()
    end)
    table.sort(problems, function(a, b) return a.folder < b.folder end)
    return found, problems
end

return M
