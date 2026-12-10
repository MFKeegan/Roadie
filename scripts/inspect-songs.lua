-- Parses song folders outside the game (song packs in subfolders too) and prints what Roadie reads from
-- them: a quick way to check real Moonscraper songs.
--
--   lua scripts/inspect-songs.lua "<Songs folder or one song folder>" [--notes]
--
-- --notes also prints every Expert note.

package.path = "mod/Roadie/Scripts/?.lua;" .. package.path
local songs = require("roadie.songs")
local dirs = require("roadie.dirs")

local path, show_notes = nil, false
for _, a in ipairs(arg) do
    if a == "--notes" then show_notes = true else path = a end
end
if not path then
    io.stderr:write('usage: lua scripts/inspect-songs.lua "<folder>" [--notes]\n')
    os.exit(2)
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
-- dir and find print full paths, so give them one
if package.config:sub(1, 1) == "\\" then
    path = path:gsub("/", "\\")
    if not path:match("^%a:") and not path:match("^\\\\") then
        local p = io.popen("cd")
        path = p:read("l") .. "\\" .. path
        p:close()
    end
elseif path:sub(1, 1) ~= "/" then
    path = os.getenv("PWD") .. "/" .. path
end
local tree, err = dirs.tree(path)
if not tree then
    io.stderr:write(path .. ": " .. err .. "\n")
    os.exit(2)
end
-- A single song folder is scanned as a folder holding just that song.
local root = tree
for _, f in ipairs(tree.__files) do
    local name = f.__name:lower()
    if name == "notes.chart" or name == "notes.mid" or name == "song.ini" then
        root = { __files = {}, [path:match("[^/\\]+$") or path] = tree }
    end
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
