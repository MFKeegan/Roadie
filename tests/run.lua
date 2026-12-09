-- Test runner. Run from the repo root:
--
--   lua tests/run.lua                 all tests
--   lua tests/run.lua unit            only tests/unit (also: e2e, fuzz)
--   lua tests/run.lua --filter ini    only tests whose name contains "ini"
--   lua tests/run.lua --verbose       list every test
--   lua tests/run.lua --coverage [--min-coverage 90]   needs luacov
--
-- Exits non-zero on failure (or coverage below the minimum).

local args = { dirs = {} }
local i = 1
while i <= #arg do
    local a = arg[i]
    if a == "--filter" then i = i + 1 args.filter = arg[i]
    elseif a == "--verbose" or a == "-v" then args.verbose = true
    elseif a == "--coverage" then args.coverage = true
    elseif a == "--min-coverage" then i = i + 1 args.min_coverage = tonumber(arg[i])
    else table.insert(args.dirs, a) end
    i = i + 1
end

if args.coverage then
    local ok, runner = pcall(require, "luacov.runner")
    if not ok then
        io.stderr:write("luacov not found. Install it with: luarocks install luacov\n")
        os.exit(2)
    end
    runner.init(".luacov")
end

package.path = "tests/?.lua;mod/Roadie/Scripts/?.lua;" .. package.path

local T = require("lib.test")
local fs = require("lib.fs")
T.install_globals()

-- Every test starts with fresh Roadie modules, default config and no UE4SS globals.
local real_print = print
local UE4SS_GLOBALS = { "IterateGameDirectories", "RegisterKeyBind", "ExecuteInGameThread", "RegisterHook", "Key" }
table.insert(T.global_before, function()
    for k in pairs(package.loaded) do
        if k == "roadie" or k:match("^roadie%.") then package.loaded[k] = nil end
    end
end)
table.insert(T.global_after, function()
    _G.print = real_print
    for _, g in ipairs(UE4SS_GLOBALS) do _G[g] = nil end
end)

math.randomseed(tonumber(os.getenv("ROADIE_TEST_SEED") or "") or os.time())

local dirs = #args.dirs > 0 and args.dirs or { "unit", "fuzz", "e2e" }
local started = os.clock()
for _, d in ipairs(dirs) do
    for _, spec in ipairs(fs.find_specs(fs.join("tests", d))) do
        local ok, err = pcall(dofile, spec)
        if not ok then
            print("ERROR loading " .. spec .. ": " .. tostring(err))
            os.exit(1)
        end
    end
end

local r = T.run({ filter = args.filter, verbose = args.verbose })
print(string.format("\n%d passed, %d failed, %d pending (%.1fs cpu)", r.passed, r.failed, r.pending, os.clock() - started))

local exit_code = r.failed == 0 and 0 or 1

if args.coverage then
    local runner = require("luacov.runner")
    runner.shutdown()
    require("luacov.reporter").report()
    local report = fs.read("luacov.report.out") or ""
    local total = report:match("\nTotal%s+%d+%s+%d+%s+([%d%.]+)%%")
    print("Coverage of mod/: " .. (total and (total .. "%") or "unknown") .. " (details in luacov.report.out)")
    if args.min_coverage and (not total or tonumber(total) < args.min_coverage) then
        print("Coverage is below the minimum of " .. args.min_coverage .. "%")
        exit_code = 1
    end
end

os.exit(exit_code)
