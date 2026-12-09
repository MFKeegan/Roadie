describe("hooks.install", function()
    local hooks, lines, binds, queued
    before_each(function()
        lines, binds, queued = {}, {}, {}
        print = function(s) lines[#lines + 1] = s end
        Key = { F7 = 118, F8 = 119 }
        RegisterKeyBind = function(key, fn) binds[#binds + 1] = { key = key, fn = fn } end
        ExecuteInGameThread = function(fn) queued[#queued + 1] = fn end
        hooks = require("roadie.hooks")
    end)

    local function ctx(key)
        return { config = { rescan_key = key }, state = { songs = {} }, rescan = spy() }
    end

    it("binds the configured rescan key", function()
        hooks.install(ctx("F8"))
        expect(#binds).to_be(1)
        expect(binds[1].key).to_be(119)
    end)

    it("rescans on the game thread, not inside the key handler", function()
        local c = ctx("F7")
        hooks.install(c)
        binds[1].fn()
        expect(c.rescan.call_count()).to_be(0)
        expect(#queued).to_be(1)
        queued[1]()
        expect(c.rescan.call_count()).to_be(1)
    end)

    it("warns and binds nothing for an unknown key name", function()
        hooks.install(ctx("NotAKey"))
        expect(#binds).to_be(0)
        expect(table.concat(lines)).to_contain("Unknown rescan_key 'NotAKey'")
    end)

    it("warns instead of crashing when the Key table is missing", function()
        Key = nil
        expect(function() hooks.install(ctx("F7")) end).not_to_error()
        expect(#binds).to_be(0)
        expect(table.concat(lines)).to_contain("Unknown rescan_key")
    end)

    it("handles a nil rescan_key", function()
        expect(function() hooks.install(ctx(nil)) end).not_to_error()
        expect(table.concat(lines)).to_contain("Unknown rescan_key 'nil'")
    end)

    it("logs that it finished installing", function()
        hooks.install(ctx("F7"))
        expect(table.concat(lines)).to_contain("Hooks installed")
    end)
end)
