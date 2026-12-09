local fs = require("lib.fs")

describe("dirs.command", function()
    local dirs
    before_each(function() dirs = require("roadie.dirs") end)

    it("uses dir on Windows, checking the folder exists first", function()
        expect(dirs.command("D:\\My Songs", true)).to_be(
            'if exist "D:\\My Songs\\*" (echo ?D& dir /s /b /a:d "D:\\My Songs" 2>nul& echo ?F& '
            .. 'dir /s /b /a:-d "D:\\My Songs" 2>nul) else (echo ?M)')
    end)

    it("handles a drive root on Windows", function()
        expect(dirs.command("D:\\", true)).to_contain('if exist "D:\\*"')
    end)

    it("uses find elsewhere and quotes single quotes", function()
        local cmd = dirs.command("/tmp/it's here", false)
        expect(cmd).to_contain("if [ -d '/tmp/it'\\''s here' ]")
        expect(cmd).to_contain("find '/tmp/it'\\''s here' -mindepth 1 -type f")
    end)
end)

describe("dirs.parse_listing", function()
    local dirs
    before_each(function() dirs = require("roadie.dirs") end)

    local listing = table.concat({
        "?D",
        "D:\\Songs\\Pack",
        "D:\\Songs\\Pack\\Song A",
        "D:\\Songs\\Song B",
        "?F",
        "D:\\Songs\\readme.txt",
        "D:\\Songs\\Pack\\Song A\\song.ini",
        "D:\\Songs\\Song B\\notes.chart",
        "D:\\Songs\\Song B\\song.ogg",
    }, "\r\n")

    it("builds the IterateGameDirectories shape", function()
        local root = dirs.parse_listing("D:\\Songs", listing, "\\")
        expect(root.__absolute_path).to_be("D:\\Songs")
        expect(root.__name).to_be("Songs")
        expect(root.__files).to_equal({ { __name = "readme.txt", __absolute_path = "D:\\Songs\\readme.txt" } })
        expect(root.Pack["Song A"].__absolute_path).to_be("D:\\Songs\\Pack\\Song A")
        expect(root.Pack["Song A"].__files).to_equal({
            { __name = "song.ini", __absolute_path = "D:\\Songs\\Pack\\Song A\\song.ini" },
        })
        expect(#root["Song B"].__files).to_be(2)
    end)

    it("matches the folder's own path case-insensitively", function()
        local root = dirs.parse_listing("d:\\songs", "?D\nD:\\Songs\\X\n?F\n", "\\")
        expect(root.X).to_be_truthy()
    end)

    it("ignores lines outside the folder and before the markers", function()
        local root = dirs.parse_listing("D:\\Songs", "noise\n?D\nC:\\Other\n?F\nC:\\Other\\f\n", "\\")
        expect(root.__files).to_equal({})
        expect(root.Other).to_be_nil()
    end)

    it("lists a drive root", function()
        local root = dirs.parse_listing("D:\\", "?D\nD:\\Songs\n?F\nD:\\Songs\\a.ogg\n", "\\")
        expect(root.__name).to_be("D:")
        expect(root.Songs.__files[1].__absolute_path).to_be("D:\\Songs\\a.ogg")
    end)

    it("handles an empty folder", function()
        local root = dirs.parse_listing("D:\\Empty", "?D\n?F\n", "\\")
        expect(root.__files).to_equal({})
    end)

    it("reports a missing folder", function()
        local root, err = dirs.parse_listing("D:\\Nope", "?M\n", "\\")
        expect(root).to_be_nil()
        expect(err).to_be("folder not found")
    end)

    it("reports output without markers", function()
        local root, err = dirs.parse_listing("D:\\Songs", "'dir' is not recognized\n", "\\")
        expect(root).to_be_nil()
        expect(err).to_be("could not list the folder")
    end)

    it("handles POSIX paths", function()
        local root = dirs.parse_listing("/music/", "?D\n/music/a\n?F\n/music/a/song.ini\n", "/")
        expect(root.a.__files[1].__absolute_path).to_be("/music/a/song.ini")
    end)
end)

describe("dirs.tree", function()
    local dirs, dir
    before_each(function()
        dirs = require("roadie.dirs")
        dir = fs.tmpdir("roadie-dirs")
    end)
    after_each(function() fs.rmrf(dir) end)

    it("lists a real folder on disk", function()
        fs.write(fs.join(dir, "Pack", "Song A", "song.ini"), "")
        fs.write(fs.join(dir, "Pack", "Song A", "song.ogg"), "")
        fs.write(fs.join(dir, "Song's B", "notes.chart"), "")
        local root = assert(dirs.tree(dir))
        expect(#root.Pack["Song A"].__files).to_be(2)
        expect(root["Song's B"].__files[1].__absolute_path).to_be(fs.join(dir, "Song's B", "notes.chart"))
    end)

    -- The folder's own path goes on a cmd command line, so characters cmd
    -- treats specially must survive quoting.
    it("lists folders whose names have characters cmd treats specially", function()
        for _, name in ipairs({ "Rock & Roll (Live)", "^caret! 100% [x] {y} ;,=", "%ROADIE_SURELY_UNDEFINED% x", "it's" }) do
            local root = fs.join(dir, name)
            fs.write(fs.join(root, "Song", "song.ini"), "")
            local tree, err = dirs.tree(root)
            expect(err).to_be_nil()
            expect(tree.Song.__files[1].__absolute_path).to_be(fs.join(root, "Song", "song.ini"))
        end
    end)

    it("reports a folder that doesn't exist", function()
        local root, err = dirs.tree(fs.join(dir, "missing"))
        expect(root).to_be_nil()
        expect(err).to_be("folder not found")
    end)

    it("passes on a capture failure", function()
        local root, err = dirs.tree(dir, function() return nil, "no shell" end)
        expect(root).to_be_nil()
        expect(err).to_be("no shell")
    end)
end)

describe("dirs.expanding_variable", function()
    local dirs
    before_each(function() dirs = require("roadie.dirs") end)
    local env = { PATH = "x", OS = "x" }
    local function getenv(name) return env[name] end

    it("finds %NAME% when NAME is a set variable", function()
        expect(dirs.expanding_variable("D:\\%PATH% songs", getenv)).to_be("PATH")
        expect(dirs.expanding_variable("D:\\100% %OS%", getenv)).to_be("OS")
    end)

    it("ignores unset names, lone % signs and %%", function()
        expect(dirs.expanding_variable("D:\\%NOPE% 100%", getenv)).to_be_nil()
        expect(dirs.expanding_variable("D:\\100%%", getenv)).to_be_nil()
        expect(dirs.expanding_variable("D:\\Songs", getenv)).to_be_nil()
    end)

    it("uses the real environment by default", function()
        expect(dirs.expanding_variable("%PATH%")).to_be("PATH")
    end)

    it("makes tree refuse the folder on Windows without running anything", function()
        local was = dirs.windows
        dirs.windows = true
        local capture = spy(function() return "" end)
        local tree, err = dirs.tree("D:\\%PATH%", capture)
        dirs.windows = was
        expect(tree).to_be_nil()
        expect(err).to_contain("%PATH%")
        expect(err).to_contain("rename the folder")
        expect(capture.call_count()).to_be(0)
    end)
end)

describe("dirs.capture", function()
    local dirs
    before_each(function() dirs = require("roadie.dirs") end)

    it("returns a command's output", function()
        expect(dirs.capture("echo hello")).to_contain("hello")
    end)

    it("fails cleanly without io.popen", function()
        local real = io.popen
        rawset(io, "popen", nil)
        local out, err = dirs.capture("echo hi")
        rawset(io, "popen", real)
        expect(out).to_be_nil()
        expect(err).to_be("io.popen is not available")
    end)

    it("fails cleanly when io.popen fails", function()
        local real = io.popen
        rawset(io, "popen", function() return nil, "denied" end)
        local out, err = dirs.capture("echo hi")
        rawset(io, "popen", real)
        expect(out).to_be_nil()
        expect(err).to_be("denied")
    end)
end)
