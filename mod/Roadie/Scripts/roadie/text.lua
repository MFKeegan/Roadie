-- Text encoding helpers shared by the song.ini and notes.chart readers.

local M = {}

-- Some older editors save UTF-16 (with a byte order mark). Converts it to
-- UTF-8; other text is returned unchanged.
function M.to_utf8(text)
    local first, second = text:byte(1, 2)
    local big
    if first == 0xFF and second == 0xFE then big = false
    elseif first == 0xFE and second == 0xFF then big = true
    else return text end
    local fmt = big and ">I2" or "<I2"
    local out, pos, n = {}, 3, #text
    while pos + 1 <= n do
        local unit = string.unpack(fmt, text, pos)
        pos = pos + 2
        if unit >= 0xD800 and unit <= 0xDBFF and pos + 1 <= n then
            local low = string.unpack(fmt, text, pos)
            if low >= 0xDC00 and low <= 0xDFFF then
                unit = 0x10000 + ((unit - 0xD800) << 10) + (low - 0xDC00)
                pos = pos + 2
            end
        end
        -- unpaired surrogates become U+FFFD
        if unit >= 0xD800 and unit <= 0xDFFF then unit = 0xFFFD end
        out[#out + 1] = utf8.char(unit)
    end
    return table.concat(out)
end

return M
