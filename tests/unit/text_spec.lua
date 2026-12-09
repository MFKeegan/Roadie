describe("text.to_utf8", function()
    local text
    before_each(function() text = require("roadie.text") end)

    local function units(fmt, ...)
        local t = {}
        for _, u in ipairs({ ... }) do t[#t + 1] = string.pack(fmt, u) end
        return table.concat(t)
    end

    it("converts UTF-16 LE and BE with a byte order mark", function()
        expect(text.to_utf8("\255\254" .. units("<I2", 0x43, 0xE9, 0xD83C, 0xDFB8))).to_be("Cé🎸")
        expect(text.to_utf8("\254\255" .. units(">I2", 0x43, 0xE9, 0xD83C, 0xDFB8))).to_be("Cé🎸")
    end)

    it("replaces broken UTF-16 surrogates and ignores an odd last byte", function()
        expect(text.to_utf8("\255\254" .. units("<I2", 0x41, 0xD800, 0x42, 0xDC00) .. "\0")).to_be("A\239\191\189B\239\191\189")
        expect(text.to_utf8("\255\254" .. units("<I2", 0xD83C))).to_be("\239\191\189")
    end)

    it("returns other text unchanged", function()
        expect(text.to_utf8("plain")).to_be("plain")
        expect(text.to_utf8("")).to_be("")
        expect(text.to_utf8("\239\187\191utf-8")).to_be("\239\187\191utf-8")
    end)
end)
