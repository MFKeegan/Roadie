-- Parses song folders outside the game and prints what Roadie reads from
-- them: a quick way to check real Moonscraper songs.
--
--   lua scripts/inspect-songs.lua "<Songs folder or one song folder>" [--notes]
--
-- --notes also prints every Expert note.

package.path = "mod/Roadie/Scripts/?.lua;" .. package.path
local songs = require("roadie.songs")

local path, show_notes = nil, false
for _, a in ipairs(arg) do
    if a == "--notes" then show_notes = true else path = a end
end
if not path then
    io.stderr:write('usage: lua scripts/inspect-songs.lua "<folder>" [--notes]\n')
    os.exit(2)
end

local windows = package.config:sub(1, 1) == "\\"

local function list(dir, dirs)
    local cmd = windows
        and string.format('dir /b %s "%s" 2>nul', dirs and "/ad" or "/a-d", dir)
        or string.format('find "%s" -mindepth 1 -maxdepth 1 -type %s -printf "%%f\\n" 2>/dev/null', dir, dirs and "d" or "f")
    local out, p = {}, io.popen(cmd)
    for line in p:lines() do out[#out + 1] = line end
    p:close()
    table.sort(out)
    return out
end

-- A directory node shaped like UE4SS's IterateGameDirectories().
local function node(dir)
    local n = { __files = {} }
    for _, f in ipairs(list(dir, false)) do
        n.__files[#n.__files + 1] = { __name = f, __absolute_path = dir .. "/" .. f }
    end
    return n
end

local function count(list_) return list_ and #list_ or 0 end

local function report(song)
    print(string.format("%s - %s  [%s]", song.artist, song.name, song.chart:match("[^/\\]+$")))
    local t0 = os.clock()
    local chart, err = songs.load_chart(song)
    if not chart then
        print("  ERROR: " .. err)
        return false
    end
    local last = chart.tempos[#chart.tempos]
    print(string.format("  parsed in %.0f ms; resolution %d; %d tempo change(s), first %.1f BPM, last %.1f BPM at %.1fs; %d section(s)",
        (os.clock() - t0) * 1000, chart.resolution, #chart.tempos, chart.tempos[1].bpm, last.bpm, last.time, #chart.sections))
    local instruments = {}
    for inst in pairs(chart.tracks) do instruments[#instruments + 1] = inst end
    table.sort(instruments)
    for _, inst in ipairs(instruments) do
        local parts = {}
        for _, diff in ipairs({ "easy", "medium", "hard", "expert" }) do
            local t = chart.tracks[inst][diff]
            if t then
                local kinds = {}
                for _, n in ipairs(t.notes) do
                    local k = n.type or (n.cymbal and "cymbal") or nil
                    if k then kinds[k] = (kinds[k] or 0) + 1 end
                end
                local detail = {}
                for _, k in ipairs({ "hopo", "tap", "cymbal" }) do
                    if kinds[k] then detail[#detail + 1] = kinds[k] .. " " .. k end
                end
                parts[#parts + 1] = string.format("%s %d%s", diff, #t.notes, #detail > 0 and " (" .. table.concat(detail, ", ") .. ")" or "")
            end
        end
        local expert = chart.tracks[inst].expert
        local extra = expert and string.format("; Expert: %d star power, %d solo(s)", count(expert.star_power), count(expert.solos)) or ""
        local drums = expert and expert.pro ~= nil and string.format("; %s%s", expert.five_lane and "5-lane" or "4-lane", expert.pro and " pro" or "") or ""
        print(string.format("  %-12s %s%s%s", inst, table.concat(parts, ", "), extra, drums))
        if show_notes and expert then
            for _, n in ipairs(expert.notes) do
                print(string.format("      %8.3fs  tick %-7d %-24s %s", n.time, n.tick,
                    n.lanes and table.concat(n.lanes, "+") or n.lane, n.type or (n.cymbal and "cymbal") or ""))
            end
        end
    end
    if chart.vocals then
        print(string.format("  %-12s %d note(s), %d lyric(s), %d phrase(s)", "vocals",
            #chart.vocals.notes, #chart.vocals.lyrics, #chart.vocals.phrases))
    end
    return true
end

path = path:gsub("[/\\]+$", "")
local root = { __files = {} }
local subdirs = list(path, true)
local own = node(path)
local is_song = false
for _, f in ipairs(own.__files) do
    local name = f.__name:lower()
    if name == "notes.chart" or name == "notes.mid" or name == "song.ini" then is_song = true end
end
if is_song then
    root[path:match("[^/\\]+$") or path] = own
else
    for _, d in ipairs(subdirs) do root[d] = node(path .. "/" .. d) end
end

local found, problems = songs.scan(root)
local ok = true
for _, s in ipairs(found) do
    if not report(s) then ok = false end
end
for _, p in ipairs(problems) do
    print(string.format("SKIPPED %s: %s", p.folder, p.reason))
end
print(string.format("\n%d song(s) found, %d skipped", #found, #problems))
os.exit(ok and 0 or 1)
