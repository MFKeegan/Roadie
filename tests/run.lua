-- Plain Lua 5.4 tests for the parts of Roadie that don't need the game.
-- Run from the repo root:  lua tests/run.lua

package.path = "mod/Roadie/Scripts/?.lua;" .. package.path

local failures, passed = 0, 0
local function test(name, fn)
    local ok, err = pcall(fn)
    if ok then passed = passed + 1 else
        failures = failures + 1
        print("FAIL " .. name .. "\n     " .. tostring(err))
    end
end
local function eq(a, b, msg)
    if a ~= b then error((msg or "") .. " expected " .. tostring(b) .. ", got " .. tostring(a), 2) end
end

local ini = require("roadie.ini")
local songs = require("roadie.songs")
local gamedirs = require("roadie.gamedirs")

-- Build a node shaped like UE4SS's IterateGameDirectories() output.
local FIX = "tests/fixtures/Songs/"
local function dir(path, names)
    local files = {}
    for _, n in ipairs(names) do files[#files + 1] = { __name = n, __absolute_path = path .. n } end
    return { __files = files }
end
local function fixture_root()
    return {
        __files = { { __name = "README.txt", __absolute_path = "x" } },
        ["Good Song"] = dir(FIX .. "Good Song/", { "song.ini", "notes.mid", "song.ogg", "Guitar.OGG", "album.png" }),
        NoChart = dir(FIX .. "NoChart/", { "song.ini", "song.ogg" }),
        NoIni = dir(FIX .. "NoIni/", { "notes.mid" }),
    }
end

test("ini: sections, case, comments, BOM, CRLF", function()
    local d = ini.parse("\239\187\191; top\r\n[Song]\r\nName = A = B \r\n# c\r\nYEAR=1999\r\n")
    eq(d.song.name, "A = B")
    eq(d.song.year, "1999")
end)

test("ini: keys before any section go to the root", function()
    eq(ini.parse("a=1\n[s]\nb=2").a, "1")
end)

test("songs: scans valid song and reports problems", function()
    local found, problems = songs.scan(fixture_root())
    eq(#found, 1, "songs")
    local s = found[1]
    eq(s.id, "Good Song"); eq(s.name, "Test Riff"); eq(s.artist, "The Fixtures")
    eq(s.year, 2026); eq(s.length_ms, 183000); eq(s.difficulty.guitar, 4); eq(s.charter, "Roadie")
    eq(s.chart, FIX .. "Good Song/notes.mid")
    eq(s.audio.song, FIX .. "Good Song/song.ogg")
    eq(s.audio.guitar, FIX .. "Good Song/Guitar.OGG", "stem names are case-insensitive")
    eq(s.audio.album, nil, "non-audio files ignored")
    eq(#problems, 2, "problems")
    eq(problems[1].folder, "NoChart"); eq(problems[1].reason, "missing chart (notes.mid or notes.chart)")
    eq(problems[2].folder, "NoIni"); eq(problems[2].reason, "missing song.ini")
end)

test("songs: missing artist is rejected", function()
    local node = dir("", { "song.ini", "notes.chart", "song.ogg" })
    local song, reason = songs.read_song("x", node, function() return { song = { name = "N" } } end)
    eq(song, nil); eq(reason, "song.ini is missing artist")
end)

test("songs: no audio is rejected", function()
    local node = dir("", { "song.ini", "notes.chart", "preview.ogg" })
    local _, reason = songs.read_song("x", node, function() return { song = { name = "N", artist = "A" } } end)
    eq(reason, "no audio files (e.g. song.ogg, guitar.ogg)")
end)

test("gamedirs: case-insensitive walk", function()
    local leaf = { __files = {} }
    local tree = { binaries = { WIN64 = { leaf = leaf } } }
    eq(gamedirs._walk(tree, { "Binaries", "Win64", "Leaf" }), leaf)
    eq(gamedirs._walk(tree, { "Binaries", "Missing" }), nil)
end)

test("gamedirs: finds default Songs folder via IterateGameDirectories", function()
    local songsNode = { __files = {} }
    IterateGameDirectories = function()
        return { Game = { Binaries = { Win64 = { ue4ss = { Mods = { Roadie = { Songs = songsNode } } } } } } }
    end
    eq((gamedirs.find_songs_dir()), songsNode)
    IterateGameDirectories = nil
    eq((gamedirs.find_songs_dir()), nil)
end)

test("main.lua: loads with stubbed UE4SS globals and rescans on key", function()
    local bound, lines = nil, {}
    local realPrint = print
    Key = { F7 = 118 }
    RegisterKeyBind = function(k, fn) eq(k, 118); bound = fn end
    ExecuteInGameThread = function(fn) fn() end
    IterateGameDirectories = function()
        return { Game = { Binaries = { Win64 = { ue4ss = { Mods = { Roadie = { Songs = fixture_root() } } } } } } }
    end
    print = function(s) lines[#lines + 1] = s end
    local ok, err = pcall(dofile, "mod/Roadie/Scripts/main.lua")
    print = realPrint
    assert(ok, err)
    local out = table.concat(lines)
    assert(out:find("Found 1 custom song", 1, true), out)
    assert(out:find("Skipping NoChart", 1, true), out)
    assert(bound, "rescan key not bound")
    lines = {}; print = function(s) lines[#lines + 1] = s end
    bound()
    print = realPrint
    assert(table.concat(lines):find("Found 1 custom song", 1, true), "rescan did not run")
    Key, RegisterKeyBind, ExecuteInGameThread, IterateGameDirectories = nil, nil, nil, nil
end)

print(string.format("%d passed, %d failed", passed, failures))
os.exit(failures == 0 and 0 or 1)
