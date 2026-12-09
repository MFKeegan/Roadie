local fs = require("lib.fs")

describe("ini.parse", function()
    local ini
    before_each(function() ini = require("roadie.ini") end)

    it("parses keys inside a section", function()
        expect(ini.parse("[song]\nname = A\nartist = B\n")).to_equal({ song = { name = "A", artist = "B" } })
    end)

    it("returns an empty table for empty input", function()
        expect(ini.parse("")).to_equal({})
    end)

    it("returns an empty table for only comments and blank lines", function()
        expect(ini.parse("; a\n# b\n\n   \n")).to_equal({})
    end)

    it("lowercases section and key names but not values", function()
        expect(ini.parse("[SoNg]\nNaMe = MiXeD Case\n").song.name).to_be("MiXeD Case")
    end)

    it("trims whitespace around section names, keys and values", function()
        expect(ini.parse("[  song  ]\n   name   =   Spaced Out   \n").song.name).to_be("Spaced Out")
    end)

    it("keeps '=' characters inside values", function()
        expect(ini.parse("[song]\nname = a=b=c\n").song.name).to_be("a=b=c")
    end)

    it("allows empty values", function()
        expect(ini.parse("[song]\nalbum =\n").song.album).to_be("")
    end)

    it("lets a repeated key overwrite the earlier one", function()
        expect(ini.parse("[song]\nname = first\nname = second\n").song.name).to_be("second")
    end)

    it("merges a section that appears twice", function()
        expect(ini.parse("[song]\na=1\n[other]\nx=0\n[song]\nb=2\n").song).to_equal({ a = "1", b = "2" })
    end)

    it("puts keys before any section at the top level", function()
        local d = ini.parse("loose = 1\n[song]\nname = A\n")
        expect(d.loose).to_be("1")
        expect(d.song.name).to_be("A")
    end)

    it("strips a UTF-8 byte order mark", function()
        expect(ini.parse("\239\187\191[song]\nname = A\n").song.name).to_be("A")
    end)

    it("reads UTF-16 files, as some editors save them", function()
        local function utf16(str, fmt)
            local t = { fmt == "<I2" and "\255\254" or "\254\255" }
            for _, c in utf8.codes(str) do t[#t + 1] = string.pack(fmt, c) end
            return table.concat(t)
        end
        for _, fmt in ipairs({ "<I2", ">I2" }) do
            expect(ini.parse(utf16("[song]\r\nname=Café\r\nartist=B\r\n", fmt)).song).to_equal({ name = "Café", artist = "B" })
        end
    end)

    it("handles Windows line endings", function()
        expect(ini.parse("[song]\r\nname = A\r\nartist = B\r\n").song).to_equal({ name = "A", artist = "B" })
    end)

    it("handles a missing trailing newline", function()
        expect(ini.parse("[song]\nname = A").song.name).to_be("A")
    end)

    it("ignores lines without '='", function()
        expect(ini.parse("[song]\njust some text\nname = A\n").song).to_equal({ name = "A" })
    end)

    it("ignores comment lines starting with ; or #", function()
        expect(ini.parse("[song]\n; name = no\n# artist = no\nname = yes\n").song).to_equal({ name = "yes" })
    end)

    it("keeps UTF-8 text in values intact", function()
        expect(ini.parse("[song]\nartist = Mötley Crüe 曲\n").song.artist).to_be("Mötley Crüe 曲")
    end)

    -- Regression: found by the fuzzer (seed 1796841690). Used to crash with
    -- "attempt to index a string value".
    it("replaces a loose key with a section of the same name", function()
        local d = ini.parse("song = loose\n[song]\nname = A\n")
        expect(d.song).to_equal({ name = "A" })
    end)

    it("treats an empty section header as a section named ''", function()
        expect(ini.parse("[]\na = 1\n")[""]).to_equal({ a = "1" })
    end)
end)

describe("ini.parse_file", function()
    local ini, dir
    before_each(function()
        ini = require("roadie.ini")
        dir = fs.tmpdir("roadie-ini")
    end)
    after_each(function() fs.rmrf(dir) end)

    it("reads and parses a file", function()
        local path = fs.join(dir, "song.ini")
        fs.write(path, "[song]\r\nname = From Disk\r\n")
        expect(ini.parse_file(path).song.name).to_be("From Disk")
    end)

    it("returns nil and an error for a missing file", function()
        local data, err = ini.parse_file(fs.join(dir, "nope.ini"))
        expect(data).to_be_nil()
        expect(err).to_be_truthy()
    end)

    it("parses the checked-in fixture", function()
        local d = ini.parse_file("tests/fixtures/Songs/Good Song/song.ini")
        expect(d.song.name).to_be("Test Riff")
        expect(d.song.song_length).to_be("183000")
    end)
end)
