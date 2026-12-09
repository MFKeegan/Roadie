# Testing

Testing is a core part of Roadie. A mod that breaks someone's game, or quietly skips their songs, is worse than no mod. Every change should come with tests.

## Quick start

Install Lua 5.4 once (`winget install DEVCOM.Lua`), then from the repo root:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/test.ps1              # everything
powershell -ExecutionPolicy Bypass -File scripts/test.ps1 unit         # one layer: unit, fuzz or e2e
powershell -ExecutionPolicy Bypass -File scripts/test.ps1 -Filter ini  # tests whose name contains "ini"
powershell -ExecutionPolicy Bypass -File scripts/test.ps1 -Coverage    # needs: luarocks install luacov
```

Or directly: `lua tests/run.lua [unit|fuzz|e2e] [--filter text] [--verbose] [--coverage --min-coverage 90]`.

Lint: `luarocks install argparse`, then `luarocks install luacheck --deps-mode=none` (on Windows without a C compiler) or `luarocks install luacheck`, then `lua scripts/lint.lua`.

## Layers

| Layer | Folder | What it covers | Speed |
|---|---|---|---|
| Unit | `tests/unit` | Each module on its own: ini parser, song validation, folder lookup, logging, hooks, `main.lua` | < 1 s |
| Fuzz | `tests/fuzz` | Random and generated input must never crash the parser or scanner; generated INI files must round-trip | < 1 s |
| E2E (simulated) | `tests/e2e` | The mod installed in a fake game folder and loaded through a fake UE4SS; both release zips built, extracted and booted; bad UE4SS downloads rejected; the installer run silently against fake game installs (Windows) | ~1 min |
| In-game | not automated yet | The real game with real UE4SS | manual |

### The fake UE4SS (`tests/lib/fake_ue4ss.lua`)

It creates `<temp>/STAGE TOUR/StageTour/Binaries/Win64/ue4ss/Mods`, copies the mod in, and loads it the way UE4SS does: only if `enabled.txt` exists, with `Scripts/` on `package.path`. It provides the UE4SS functions Roadie uses (`IterateGameDirectories` built from the real files on disk, `RegisterKeyBind`, `ExecuteInGameThread`, `RegisterHook`, `print`). Tests then:

- `host:add_song(...)` / `host:remove_song(...)` to change the Songs folder
- `host:press("F7")` to press a key, which also runs queued game-thread work
- `host:log_text()` / `host:errors()` to check what a player would see in `UE4SS.log`

It models UE4SS from its documentation and bundled mods. It can't tell us anything about Stage Tour itself, or about places where the real UE4SS behaves differently. That's what the in-game tests are for.

### Release zip tests

`tests/e2e/package_spec.lua` builds both release zips with a small fake UE4SS zip, so it runs offline. It checks the exact contents of each zip, that UE4SS files are shipped unmodified, and that a checksum mismatch or a malformed UE4SS zip stops the build. Set `ROADIE_NETWORK_TESTS=1` to also build with the real UE4SS download (CI does this on Linux).

### Installer tests

`tests/e2e/installer_spec.lua` builds a test installer (fake UE4SS, its own AppId, no Add/Remove Programs entry) and runs silent installs into fake game folders: fresh install, existing UE4SS, refusing bad folders and another tool's `dwmapi.dll`, upgrades, uninstalling, and finding the game through fake Steam and Epic setups. Windows only, and needs Inno Setup 6; skipped otherwise. Takes about 40 seconds.

### Fuzz tests

Seeded so failures can be replayed:

```powershell
$env:ROADIE_TEST_SEED = 1796841690; $env:ROADIE_FUZZ_ITERATIONS = 5000; lua tests/run.lua fuzz
```

The fuzzer has already found one real bug: a stray `song=` line before `[song]` in `song.ini` crashed the parser and would have stopped Roadie from loading. When the fuzzer finds something, fix it and add the failing input as a named regression test in `tests/unit`.

## Rules

- **Every bug fix gets a regression test** that fails without the fix.
- **Coverage of `mod/` stays at or above 90%** (CI enforces it; currently 100%).
- **Tests prove they can fail.** When adding a test, briefly break the code it covers and check that the test fails. All 5 deliberate bugs tried while writing the current suite were caught.
- **One bad song must never break the mod.** Anything that reads player files needs a test for malformed input.
- **No game files in tests.** Fixtures are made-up songs with empty audio files.

## CI

`.github/workflows/ci.yml` runs on every push and pull request:

- **lint**: luacheck on `mod/`, `tests/` and `scripts/`
- **test-linux**: all tests with coverage (90% minimum), plus extra fuzzing with a fresh seed; the coverage report is uploaded as an artifact
- **test-windows**: all tests on Windows, the platform players use
- **release**: only on `v*` tags, and only if everything above passed

## In-game tests (after launch)

These need the real game, so for now they're a manual checklist. Once the hooks exist, the plan is a `RoadieSelfTest` UE4SS mod that runs these checks inside the game and writes results to a file, plus a script that launches the game, waits for the file and reports.

Manual checklist for each release:

- [ ] UE4SS loads and `UE4SS.log` shows `[Roadie] [INFO] Roadie <version> loading`
- [ ] Songs in `Songs/` are found; broken ones are listed with a reason
- [ ] F7 rescans after adding or removing a song while the game runs
- [ ] **Non-ASCII folder names** (for example `Mötley Crüe`). On Windows, standard Lua's `io.open` can't open paths with non-ASCII characters. If UE4SS's Lua has the same limitation, these songs will fail to load and Roadie needs a workaround.
- [ ] Custom songs appear in the song list (once implemented)
- [ ] A custom song plays with correct audio and chart sync (once implemented)
- [ ] The game still works normally with Roadie installed and no songs
- [ ] Online (once implemented): two players with the same custom song can play it together
- [ ] Online (once implemented): a player missing the song gets a clear message, not a crash or desync
- [ ] Custom songs never submit scores to the official leaderboards
