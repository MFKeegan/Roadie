describe("log", function()
    local log, config, lines
    before_each(function()
        lines = {}
        print = function(s) lines[#lines + 1] = s end
        config = require("roadie.config")
        log = require("roadie.log")
    end)
    after_each(function() config.debug = false end)

    it("prefixes messages with [Roadie] and the level", function()
        log.info("hello %s", "world")
        log.warn("careful")
        log.error("bad %d", 42)
        expect(lines).to_equal({
            "[Roadie] [INFO] hello world\n",
            "[Roadie] [WARN] careful\n",
            "[Roadie] [ERROR] bad 42\n",
        })
    end)

    it("hides debug messages unless config.debug is on", function()
        log.debug("hidden")
        expect(#lines).to_be(0)
        config.debug = true
        log.debug("shown %d", 1)
        expect(lines).to_equal({ "[Roadie] [DEBUG] shown 1\n" })
    end)

    it("never throws on a bad format string; it prints the raw text instead", function()
        expect(function() log.info("%d percent", "not a number") end).not_to_error()
        expect(lines[1]).to_be("[Roadie] [INFO] %d percent\n")
    end)

    it("handles missing format arguments", function()
        expect(function() log.warn("%s and %s", "one") end).not_to_error()
        expect(lines[1]).to_contain("%s and %s")
    end)

    it("prints literal percent signs when there are no arguments", function()
        log.info("100%% done")
        expect(lines[1]).to_be("[Roadie] [INFO] 100% done\n")
    end)
end)
