-- Rebuilds the binary fixtures. Run from the repo root:
--   lua tests/fixtures/make_fixtures.lua
package.path = "tests/?.lua;" .. package.path
local W = require("lib.midi_writer")

-- Good Song/notes.mid: a short Expert guitar riff with star power and sections.
local data = W.file({
    { { 0, "name", "Test Riff" }, { 0, "tempo", 120 }, { 0, "ts", 4, 2 } },
    { { 0, "name", "EVENTS" }, { 0, "text", "[section Intro]" }, { 1920, "text", "[section Riff]" } },
    { { 0, "name", "PART GUITAR" },
      { 0, "note", 96, 0 }, { 240, "note", 97, 0 }, { 480, "note", 98, 0 }, { 480, "note", 99, 0 },
      { 960, "note", 100, 480 }, { 1920, "note", 96, 0 }, { 2040, "note", 97, 0 },
      { 0, "note", 116, 960 } },
}, { division = 480 })
local f = assert(io.open("tests/fixtures/Songs/Good Song/notes.mid", "wb"))
f:write(data)
f:close()
print("wrote tests/fixtures/Songs/Good Song/notes.mid (" .. #data .. " bytes)")
