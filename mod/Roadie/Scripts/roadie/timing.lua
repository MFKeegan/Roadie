-- Tempo map: converts chart ticks to seconds from the start of the chart.

local M = {}
M.__index = M

M.DEFAULT_BPM = 120

-- resolution: ticks per beat (quarter note).
-- tempos: list of { tick = n, bpm = n } in any order. Of two changes on the
-- same tick, the later one in the list wins. Without a change at tick 0 the
-- chart starts at DEFAULT_BPM.
function M.new(resolution, tempos)
    local list = {}
    for i, t in ipairs(tempos or {}) do
        if t.bpm > 0 and t.tick >= 0 then list[#list + 1] = { tick = t.tick, bpm = t.bpm, i = i } end
    end
    table.sort(list, function(a, b)
        if a.tick ~= b.tick then return a.tick < b.tick end
        return a.i < b.i
    end)

    local map = {}
    for _, t in ipairs(list) do
        if #map > 0 and map[#map].tick == t.tick then
            map[#map].bpm = t.bpm
        else
            map[#map + 1] = { tick = t.tick, bpm = t.bpm }
        end
    end
    if #map == 0 or map[1].tick > 0 then table.insert(map, 1, { tick = 0, bpm = M.DEFAULT_BPM }) end

    local time = 0
    for i, t in ipairs(map) do
        if i > 1 then
            local prev = map[i - 1]
            time = time + (t.tick - prev.tick) / resolution * 60 / prev.bpm
        end
        t.time = time
    end
    return setmetatable({ resolution = resolution, tempos = map }, M)
end

-- Seconds at `tick`.
function M:time(tick)
    local map = self.tempos
    local lo, hi = 1, #map
    while lo < hi do
        local mid = (lo + hi + 1) // 2
        if map[mid].tick <= tick then lo = mid else hi = mid - 1 end
    end
    local seg = map[lo]
    return seg.time + (tick - seg.tick) / self.resolution * 60 / seg.bpm
end

-- Time signatures with times: list of { tick, numerator, denominator }.
function M:time_signatures(list)
    local out = {}
    for _, ts in ipairs(list) do
        out[#out + 1] = { tick = ts.tick, numerator = ts.numerator, denominator = ts.denominator, time = self:time(ts.tick) }
    end
    table.sort(out, function(a, b) return a.tick < b.tick end)
    return out
end

return M
