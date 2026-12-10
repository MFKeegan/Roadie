-- Property tests: random input must never crash the parser, and generated
-- INI files must parse back to what generated them.
-- Reproduce a failure with ROADIE_TEST_SEED=<seed printed below>.

local SEED = tonumber(os.getenv("ROADIE_TEST_SEED") or "") or os.time()
local ITERATIONS = tonumber(os.getenv("ROADIE_FUZZ_ITERATIONS") or "") or 500

local function rng(seed)
    local state = seed
    return function(lo, hi)
        state = (state * 1103515245 + 12345) % 2147483648
        return lo + state % (hi - lo + 1)
    end
end

local function random_bytes(r, n)
    local t = {}
    for i = 1, n do t[i] = string.char(r(0, 255)) end
    return table.concat(t)
end

-- Text made from INI-ish building blocks, to hit more parser branches than pure noise.
local PIECES = { "[", "]", "=", ";", "#", "\n", "\r\n", "\r", " ", "\t", "song", "name", "artist", "\239\187\191", "é", "%", "[song]", "=\n" }
local function random_ini_ish(r, n)
    local t = {}
    for i = 1, n do t[i] = PIECES[r(1, #PIECES)] end
    return table.concat(t)
end

local SAFE = "abcdefghijklmnopqrstuvwxyz0123456789_"
local function random_word(r, min, max)
    local t = {}
    for i = 1, r(min, max) do local k = r(1, #SAFE) t[i] = SAFE:sub(k, k) end
    return table.concat(t)
end

describe("ini fuzz (seed " .. SEED .. ")", function()
    local ini
    before_each(function() ini = require("roadie.ini") end)

    it("never errors on random bytes", function()
        local r = rng(SEED)
        for i = 1, ITERATIONS do
            local input = random_bytes(r, r(0, 200))
            local ok, err = pcall(ini.parse, input)
            if not ok then error("iteration " .. i .. ": " .. tostring(err) .. "\ninput: " .. string.format("%q", input)) end
            expect(type(err)).to_be("table")
        end
    end)

    it("never errors on INI-like noise, and every value is a trimmed string", function()
        local r = rng(SEED + 1)
        for i = 1, ITERATIONS do
            local input = random_ini_ish(r, r(0, 60))
            local ok, result = pcall(ini.parse, input)
            if not ok then error("iteration " .. i .. ": " .. tostring(result) .. "\ninput: " .. string.format("%q", input)) end
            for _, v in pairs(result) do
                local values = type(v) == "table" and v or { v }
                for _, s in pairs(values) do
                    expect(type(s)).to_be("string")
                    expect(s:match("^%s") == nil and s:match("%s$") == nil).to_be_truthy()
                end
            end
        end
    end)

    it("round-trips generated files", function()
        local r = rng(SEED + 2)
        local endings = { "\n", "\r\n" }
        for i = 1, ITERATIONS do
            local expected, lines = {}, {}
            for _ = 1, r(1, 4) do
                local section = random_word(r, 1, 8)
                expected[section] = expected[section] or {}
                lines[#lines + 1] = "[" .. section .. "]"
                for _ = 1, r(0, 6) do
                    local key, value = random_word(r, 1, 10), random_word(r, 0, 20)
                    expected[section][key] = value
                    local pad = string.rep(" ", r(0, 2))
                    lines[#lines + 1] = pad .. key .. pad .. "=" .. pad .. value .. pad
                    if r(0, 4) == 0 then lines[#lines + 1] = "; " .. random_word(r, 0, 10) end
                end
            end
            local eol = endings[r(1, 2)]
            local text = table.concat(lines, eol)
            local actual = ini.parse(text)
            if not require("lib.test").deep_equal(actual, expected) then
                error("iteration " .. i .. " did not round-trip:\n" .. text)
            end
        end
    end)
end)

describe("songs fuzz (seed " .. SEED .. ")", function()
    local songs
    before_each(function() songs = require("roadie.songs") end)

    local NAMES = { "song.ini", "notes.mid", "notes.chart", "song.ogg", "guitar.OGG", "drums_3.wav", "bass.mp3",
        "vocals.opus", "album.png", "README", "x.ogg", ".ogg", "song.", "SONG.INI" }

    -- Names that make a folder look like a song (a song.ini, chart or audio stem).
    local SONGLIKE = { ["song.ini"] = true, ["notes.mid"] = true, ["notes.chart"] = true, ["song.ogg"] = true,
        ["guitar.OGG"] = true, ["drums_3.wav"] = true, ["bass.mp3"] = true, ["vocals.opus"] = true, ["SONG.INI"] = true }

    it("puts every song-like folder in exactly one of found/problems and never errors", function()
        local r = rng(SEED + 3)
        for i = 1, ITERATIONS / 5 do
            local root, count = { __files = {} }, 0
            for f = 1, r(0, 15) do
                local files, songlike = {}, false
                for _ = 1, r(0, 6) do
                    local name = NAMES[r(1, #NAMES)]
                    files[#files + 1] = { __name = name, __absolute_path = "p" }
                    songlike = songlike or SONGLIKE[name] == true
                end
                root["folder" .. f] = { __files = files }
                if songlike then count = count + 1 end
            end
            local metas = { false, {}, { name = "N" }, { name = "N", artist = "A" }, { name = "", artist = "" } }
            local parse = function()
                local m = metas[r(1, #metas)]
                if m == false then return nil, "unreadable" end
                return { song = m }
            end
            local ok, found, problems = pcall(songs.scan, root, parse)
            if not ok then error("iteration " .. i .. ": " .. tostring(found)) end
            expect(#found + #problems).to_be(count)
            for _, p in ipairs(problems) do expect(type(p.reason)).to_be("string") end
        end
    end)
end)
