std = "lua54"
max_line_length = 160
codes = true

-- Globals UE4SS provides to mods.
local ue4ss = {
    "RegisterHook", "RegisterKeyBind", "ExecuteInGameThread", "IterateGameDirectories",
    "StaticFindObject", "FindFirstOf", "FindAllOf", "NotifyOnNewObject", "LoopAsync",
    "Key", "ModifierKey",
}

files["mod/"] = { read_globals = ue4ss }

-- Tests install fakes for those globals and the test framework's functions.
files["tests/"] = {
    globals = {
        "print", "describe", "it", "pending", "before_each", "after_each", "before_all", "after_all", "expect", "spy",
        table.unpack(ue4ss),
    },
}
