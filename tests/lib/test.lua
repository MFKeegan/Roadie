-- Tiny dependency-free test framework (describe/it/expect/spy).
-- Runs on plain Lua 5.4 so tests work the same locally and in CI.

local T = {}

local root = { name = nil, befores = {}, afters = {}, befores_all = {}, afters_all = {}, children = {}, tests = {} }
local current = root
local results = { passed = 0, failed = 0, pending = 0, failures = {} }

-- Hooks the runner uses to reset global state around every test.
T.global_before = {}
T.global_after = {}

function T.describe(name, fn)
    local suite = { name = name, parent = current, befores = {}, afters = {}, befores_all = {}, afters_all = {}, children = {}, tests = {} }
    table.insert(current.children, suite)
    local prev = current
    current = suite
    fn()
    current = prev
end

function T.it(name, fn) table.insert(current.tests, { name = name, fn = fn }) end
function T.pending(name) table.insert(current.tests, { name = name, pending = true }) end
function T.before_each(fn) table.insert(current.befores, fn) end
function T.after_each(fn) table.insert(current.afters, fn) end
function T.before_all(fn) table.insert(current.befores_all, fn) end
function T.after_all(fn) table.insert(current.afters_all, fn) end

-- Deep equality with cycle protection.
local function deep_equal(a, b, seen)
    if a == b then return true end
    if type(a) ~= "table" or type(b) ~= "table" then return false end
    seen = seen or {}
    if seen[a] == b then return true end
    seen[a] = b
    for k, v in pairs(a) do if not deep_equal(v, b[k], seen) then return false end end
    for k in pairs(b) do if a[k] == nil then return false end end
    return true
end
T.deep_equal = deep_equal

local function show(v, depth)
    depth = depth or 0
    if type(v) == "string" then return string.format("%q", v) end
    if type(v) ~= "table" or depth > 2 then return tostring(v) end
    local parts, keys = {}, {}
    for k in pairs(v) do keys[#keys + 1] = k end
    table.sort(keys, function(x, y) return tostring(x) < tostring(y) end)
    for _, k in ipairs(keys) do parts[#parts + 1] = tostring(k) .. "=" .. show(v[k], depth + 1) end
    return "{" .. table.concat(parts, ", ") .. "}"
end
T.show = show

local function fail(msg) error(msg, 3) end

function T.expect(actual)
    local e = {}
    function e.to_be(expected)
        if actual ~= expected then fail("expected " .. show(expected) .. ", got " .. show(actual)) end
    end
    function e.to_equal(expected)
        if not deep_equal(actual, expected) then fail("expected " .. show(expected) .. "\n       got " .. show(actual)) end
    end
    function e.to_be_nil() if actual ~= nil then fail("expected nil, got " .. show(actual)) end end
    function e.to_be_truthy() if not actual then fail("expected truthy, got " .. show(actual)) end end
    function e.to_be_falsy() if actual then fail("expected falsy, got " .. show(actual)) end end
    function e.to_contain(item)
        if type(actual) == "string" then
            if not actual:find(item, 1, true) then fail("expected string to contain " .. show(item) .. "\n       in " .. show(actual)) end
            return
        end
        for _, v in ipairs(actual) do if deep_equal(v, item) then return end end
        fail("expected list to contain " .. show(item) .. ", got " .. show(actual))
    end
    function e.not_to_contain(item)
        if type(actual) == "string" then
            if actual:find(item, 1, true) then fail("expected string not to contain " .. show(item)) end
            return
        end
        for _, v in ipairs(actual) do if deep_equal(v, item) then fail("expected list not to contain " .. show(item)) end end
    end
    function e.to_match(pattern)
        if type(actual) ~= "string" or not actual:match(pattern) then fail("expected " .. show(actual) .. " to match " .. show(pattern)) end
    end
    function e.to_have_length(n)
        if #actual ~= n then fail("expected length " .. n .. ", got " .. #actual .. ": " .. show(actual)) end
    end
    function e.to_be_less_than(n)
        -- not (a < n) rather than a >= n, so NaN fails too
        local ok = actual < n
        if not ok then fail("expected " .. show(actual) .. " < " .. show(n)) end
    end
    function e.to_be_close(expected, tolerance)
        tolerance = tolerance or 1e-9
        local ok = type(actual) == "number" and math.abs(actual - expected) <= tolerance
        if not ok then fail("expected " .. show(expected) .. " (+/- " .. tolerance .. "), got " .. show(actual)) end
    end
    function e.to_error(pattern)
        local ok, err = pcall(actual)
        if ok then fail("expected an error") end
        if pattern and not tostring(err):find(pattern, 1, true) then fail("expected error containing " .. show(pattern) .. ", got " .. show(err)) end
    end
    function e.not_to_error()
        local ok, err = pcall(actual)
        if not ok then fail("expected no error, got " .. tostring(err)) end
    end
    return e
end

-- Callable spy that records calls. spy(impl) wraps an optional implementation.
function T.spy(impl)
    local s = { calls = {} }
    setmetatable(s, {
        __call = function(_, ...)
            table.insert(s.calls, table.pack(...))
            if impl then return impl(...) end
        end,
    })
    function s.call_count() return #s.calls end
    return s
end

local function full_name(suite, test_name)
    local parts = { test_name }
    while suite and suite.name do table.insert(parts, 1, suite.name) suite = suite.parent end
    return table.concat(parts, " > ")
end

local function collect_hooks(suite, field)
    local chain = {}
    while suite do table.insert(chain, 1, suite) suite = suite.parent end
    local out = {}
    for _, s in ipairs(chain) do for _, fn in ipairs(s[field]) do out[#out + 1] = fn end end
    return out
end

local function has_selected(suite, filter)
    for _, test in ipairs(suite.tests) do
        if not filter or full_name(suite, test.name):find(filter, 1, true) then return true end
    end
    for _, child in ipairs(suite.children) do if has_selected(child, filter) then return true end end
    return false
end

local run_suite

local function run_tests(suite, filter, verbose, setup_error)
    for _, test in ipairs(suite.tests) do
        local name = full_name(suite, test.name)
        if not filter or name:find(filter, 1, true) then
            if test.pending then
                results.pending = results.pending + 1
                if verbose then print("  PENDING " .. name) end
            else
                local ok, err = true, nil
                if setup_error then ok, err = false, "before_all failed: " .. tostring(setup_error) end
                for _, fn in ipairs(T.global_before) do fn() end
                for _, fn in ipairs(collect_hooks(suite, "befores")) do
                    if ok then ok, err = pcall(fn) end
                end
                if ok then ok, err = xpcall(test.fn, debug.traceback) end
                local afters = collect_hooks(suite, "afters")
                for i = #afters, 1, -1 do
                    local aok, aerr = pcall(afters[i])
                    if ok and not aok then ok, err = false, aerr end
                end
                for _, fn in ipairs(T.global_after) do pcall(fn) end
                if ok then
                    results.passed = results.passed + 1
                    if verbose then print("  ok   " .. name) end
                else
                    results.failed = results.failed + 1
                    table.insert(results.failures, { name = name, err = err })
                    print("  FAIL " .. name)
                end
            end
        end
    end
    for _, child in ipairs(suite.children) do run_suite(child, filter, verbose, setup_error) end
end

-- A before_all failure fails every test in that describe, including nested
-- ones, with one clear message (instead of running them half set up).
run_suite = function(suite, filter, verbose, inherited_error)
    if not has_selected(suite, filter) then return end
    local setup_error = inherited_error
    for _, fn in ipairs(suite.befores_all) do
        if not setup_error then
            local ok, err = xpcall(fn, debug.traceback)
            if not ok then setup_error = err end
        end
    end
    run_tests(suite, filter, verbose, setup_error)
    for _, fn in ipairs(suite.afters_all) do pcall(fn) end
end

function T.run(opts)
    opts = opts or {}
    run_suite(root, opts.filter, opts.verbose)
    for _, f in ipairs(results.failures) do
        print("\n" .. f.name .. "\n  " .. tostring(f.err):gsub("\n", "\n  "))
    end
    return results
end

-- Install describe/it/etc. as globals for spec files.
function T.install_globals()
    for _, k in ipairs({ "describe", "it", "pending", "before_each", "after_each", "before_all", "after_all", "expect", "spy" }) do
        _G[k] = T[k]
    end
end

return T
