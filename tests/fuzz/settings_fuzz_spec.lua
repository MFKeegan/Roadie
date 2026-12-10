-- Property tests for settings.ini, which players may edit by hand: any input
-- must parse without crashing into valid settings, and generated settings
-- must survive a save and load.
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

local PIECES = {
    "[folders]", "[", "]", "=", " = ", "\n", "\r\n", ";", "#", "\"", " ", "1", "2", "-3", "0x2", "1.5", "x",
    "D:", "\\", "/", "\\\\", "Songs", "é", "曲", "?", "|", ":", "\0", "\239\187\191",
}

local function noise(r, n)
    local t = {}
    for i = 1, n do t[i] = PIECES[r(1, #PIECES)] end
    return table.concat(t)
end

local NAME = "abcdefghijklmnopqrstuvwxyz ABC0123_-.'()&,;=#"
local function name(r)
    local t = {}
    for i = 1, r(1, 12) do local k = r(1, #NAME) t[i] = NAME:sub(k, k) end
    return table.concat(t)
end

describe("settings fuzz (seed " .. SEED .. ")", function()
    local settings
    before_each(function() settings = require("roadie.settings") end)

    -- Every folder parse keeps must be a normalized, unique, non-overlapping path.
    local function check(s)
        local ids = {}
        for i, f in ipairs(s.folders) do
            assert(math.type(f.id) == "integer" and f.id >= 1 and not ids[f.id], "bad id " .. tostring(f.id))
            ids[f.id] = true
            assert(settings.normalize_path(f.path) == f.path, "path not normalized: " .. f.path)
            for j = i + 1, #s.folders do
                local other = s.folders[j].path
                assert(not settings.contains(f.path, other) and not settings.contains(other, f.path), "overlap: " .. f.path)
            end
        end
    end

    it("parses random settings-ish text into valid settings", function()
        local r = rng(SEED)
        for _ = 1, ITERATIONS do
            local text = noise(r, r(0, 60))
            local ok, s, problems = pcall(settings.parse, text)
            assert(ok, "crashed on " .. string.format("%q", text) .. ": " .. tostring(s))
            check(s)
            assert(type(problems) == "table")
        end
    end)

    it("round-trips generated settings", function()
        local r = rng(SEED + 1)
        for _ = 1, ITERATIONS do
            local s = settings.new()
            for _ = 1, r(0, 6) do
                local parts = { string.char(r(65, 90)) .. ":" }
                for _ = 1, r(0, 4) do parts[#parts + 1] = name(r) end
                settings.add_folder(s, table.concat(parts, "\\"))
            end
            check(s)
            local back, problems = settings.parse(settings.serialize(s))
            expect(problems).to_equal({})
            expect(back).to_equal(s)
        end
    end)
end)
