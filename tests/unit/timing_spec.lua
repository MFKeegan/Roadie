-- Tick-to-seconds conversion.

describe("timing", function()
    local timing
    before_each(function() timing = require("roadie.timing") end)

    it("defaults to 120 BPM with no tempo changes", function()
        local t = timing.new(192, {})
        expect(t:time(0)).to_be(0)
        expect(t:time(192)).to_be_close(0.5)
        expect(t:time(96)).to_be_close(0.25)
        expect(timing.new(192):time(384)).to_be_close(1)
    end)

    it("starts at 120 BPM when the first change is after tick 0", function()
        local t = timing.new(100, { { tick = 200, bpm = 60 } })
        expect(t.tempos[1]).to_equal({ tick = 0, bpm = 120, time = 0 })
        expect(t:time(200)).to_be_close(1)
        expect(t:time(300)).to_be_close(2)
    end)

    it("adds up time across tempo changes", function()
        local t = timing.new(480, {
            { tick = 0, bpm = 120 },
            { tick = 960, bpm = 60 },
            { tick = 1440, bpm = 240 },
        })
        expect(t:time(960)).to_be_close(1)
        expect(t:time(1440)).to_be_close(2)
        expect(t:time(1920)).to_be_close(2.25)
        expect(t.tempos[3].time).to_be_close(2)
    end)

    it("sorts changes, and the later of two on one tick wins", function()
        local t = timing.new(192, {
            { tick = 192, bpm = 60 },
            { tick = 0, bpm = 100 },
            { tick = 0, bpm = 120 },
        })
        expect(#t.tempos).to_be(2)
        expect(t.tempos[1].bpm).to_be(120)
        expect(t:time(192)).to_be_close(0.5)
        expect(t:time(384)).to_be_close(1.5)
    end)

    it("ignores zero, negative and negative-tick tempos", function()
        local t = timing.new(192, {
            { tick = 0, bpm = 0 }, { tick = 10, bpm = -5 }, { tick = -1, bpm = 90 },
        })
        expect(#t.tempos).to_be(1)
        expect(t.tempos[1].bpm).to_be(120)
    end)

    it("finds the right tempo among many (binary search)", function()
        local tempos = {}
        for i = 0, 99 do tempos[#tempos + 1] = { tick = i * 192, bpm = 60 } end
        local t = timing.new(192, tempos)
        expect(t:time(192 * 50)).to_be_close(50)
        expect(t:time(192 * 99 + 96)).to_be_close(99.5)
    end)

    it("times and sorts time signatures", function()
        local t = timing.new(192, { { tick = 0, bpm = 60 } })
        local ts = t:time_signatures({
            { tick = 768, numerator = 3, denominator = 4 },
            { tick = 0, numerator = 4, denominator = 4 },
        })
        expect(ts).to_equal({
            { tick = 0, numerator = 4, denominator = 4, time = 0 },
            { tick = 768, numerator = 3, denominator = 4, time = 4.0 },
        })
    end)
end)
