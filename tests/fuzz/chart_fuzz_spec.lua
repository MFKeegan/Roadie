-- Property tests for the chart parsers: random and mutated input must never
-- crash them, and whatever they return must be well formed.
-- Reproduce a failure with ROADIE_TEST_SEED=<seed printed below>.

local W = require("lib.midi_writer")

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

-- Overwrites, inserts or deletes a few random bytes.
local function mutate(r, s)
    for _ = 1, r(1, 4) do
        local pos = r(1, math.max(#s, 1))
        local op = r(1, 3)
        if op == 1 then s = s:sub(1, pos - 1) .. string.char(r(0, 255)) .. s:sub(pos + 1)
        elseif op == 2 then s = s:sub(1, pos - 1) .. random_bytes(r, r(1, 4)) .. s:sub(pos)
        else s = s:sub(1, pos - 1) .. s:sub(pos + r(1, 4)) end
    end
    return s
end

-- Checks the parsed chart's shape: sorted, timed, nothing negative.
local function check_chart(c)
    assert(type(c.resolution) == "number" and c.resolution > 0, "bad resolution")
    local last_time = -1
    for _, t in ipairs(c.tempos) do
        assert(t.bpm > 0, "bad bpm")
        assert(t.time >= last_time, "tempo times go backwards")
        last_time = t.time
    end
    for inst, diffs in pairs(c.tracks) do
        for diff, track in pairs(diffs) do
            assert(#track.notes > 0, inst .. "/" .. diff .. " is empty")
            local last = -1
            for _, n in ipairs(track.notes) do
                assert(n.tick >= last, "notes out of order")
                assert(n.time == n.time and n.time >= 0, "bad note time")
                if n.lanes then
                    assert(#n.lanes > 0, "chord without lanes")
                    assert(n.length >= 0, "negative sustain")
                    assert(n.type == "strum" or n.type == "hopo" or n.type == "tap", "bad note type")
                else
                    assert(type(n.lane) == "string", "drum note without lane")
                end
                last = n.tick
            end
            for _, p in ipairs(track.star_power) do assert(p.end_time >= p.time, "phrase ends before it starts") end
        end
    end
end

local function run(parse, input, i)
    local ok, c, err = pcall(parse, input)
    if not ok then error("iteration " .. i .. ": " .. tostring(c) .. "\ninput: " .. string.format("%q", input)) end
    if c then
        local fine, problem = pcall(check_chart, c)
        if not fine then error("iteration " .. i .. ": " .. tostring(problem) .. "\ninput: " .. string.format("%q", input)) end
    else
        assert(type(err) == "string", "no reason given")
    end
end

local CHART_PIECES = {
    "[Song]", "[SyncTrack]", "[Events]", "[ExpertSingle]", "[HardDrums]", "[ExpertGHLGuitar]", "[ExpertDrums]",
    "{", "}", "\n", "\r\n", " = ", "N ", "S ", "E ", "B ", "TS ", "A ", "0", "1", "2", "5", "6", "7", "8", "32",
    "66", "192", "480", "-1", "99999999999999999999", "Resolution = ", "Offset = ", '"section x"', '"lyric y"',
    '"phrase_start"', "solo", "soloend", " ", "\t", "\239\187\191",
}

describe("chart fuzz (seed " .. SEED .. ")", function()
    local chart, midchart
    before_each(function()
        chart = require("roadie.chart")
        midchart = require("roadie.midchart")
    end)

    it(".chart parser never errors on random bytes", function()
        local r = rng(SEED)
        for i = 1, ITERATIONS do run(chart.parse, random_bytes(r, r(0, 300)), i) end
    end)

    it(".chart parser never errors on chart-like noise", function()
        local r = rng(SEED + 1)
        for i = 1, ITERATIONS do
            local t = {}
            for j = 1, r(0, 120) do t[j] = CHART_PIECES[r(1, #CHART_PIECES)] end
            local input = table.concat(t)
            run(chart.parse, input, i)
            local ok, meta = pcall(chart.read_metadata, input)
            if not ok or type(meta) ~= "table" then error("iteration " .. i .. ": " .. tostring(meta) .. "\ninput: " .. string.format("%q", input)) end
        end
    end)

    it(".chart parser handles generated charts with any notes", function()
        local r = rng(SEED + 2)
        for i = 1, ITERATIONS do
            local lines = { "[Song]", "{", "Resolution = " .. r(1, 960), "}", "[SyncTrack]", "{" }
            for _ = 1, r(0, 4) do lines[#lines + 1] = r(0, 5000) .. " = B " .. r(0, 400000) end
            lines[#lines + 1] = "}"
            for _, name in ipairs({ "ExpertSingle", "ExpertDrums", "ExpertGHLBass" }) do
                lines[#lines + 1] = "[" .. name .. "]"
                lines[#lines + 1] = "{"
                for _ = 1, r(0, 40) do
                    lines[#lines + 1] = r(0, 5000) .. " = " .. (r(1, 4) == 1 and "S " or "N ") .. r(0, 70) .. " " .. r(0, 1000)
                end
                lines[#lines + 1] = "}"
            end
            run(chart.parse, table.concat(lines, "\n"), i)
        end
    end)

    it("MIDI parser never errors on random bytes or a random body after a valid header", function()
        local r = rng(SEED + 3)
        for i = 1, ITERATIONS do
            run(midchart.parse, random_bytes(r, r(0, 200)), i)
            local body = random_bytes(r, r(0, 200))
            run(midchart.parse, "MThd" .. string.pack(">I4I2I2I2", 6, 1, 1, r(1, 960)) .. "MTrk" .. string.pack(">I4", #body) .. body, i)
        end
    end)

    it("MIDI parser never errors on mutated valid files", function()
        local r = rng(SEED + 4)
        for i = 1, ITERATIONS do
            local events = { { 0, "name", r(1, 2) == 1 and "PART GUITAR" or "PART DRUMS" } }
            for _ = 1, r(1, 30) do
                local k = r(1, 6)
                local tick = r(0, 4000)
                if k <= 4 then events[#events + 1] = { tick, "note", r(58, 127), r(0, 600), r(0, 127) }
                elseif k == 5 then events[#events + 1] = { tick, "ps", r(0, 3), r(1, 4), r(0, 1) == 1 }
                else events[#events + 1] = { tick, "text", "[ENHANCED_OPENS]" } end
            end
            local data = W.file({ { { 0, "tempo", r(30, 300) } }, events }, { division = r(1, 960) })
            run(midchart.parse, data, i)
            run(midchart.parse, mutate(r, data), i)
        end
    end)
end)
