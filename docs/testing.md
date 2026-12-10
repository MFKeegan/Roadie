# Testing

Testing is a core part of Roadie. A mod that breaks someone's game, or quietly skips their songs, is worse than no mod. Every change should come with tests.

## Quick start

With the [.NET 10 SDK](https://dotnet.microsoft.com/download) installed, from the repo root:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/test.ps1               # everything
powershell -ExecutionPolicy Bypass -File scripts/test.ps1 -Unit         # Roadie.Core tests only (a few seconds)
powershell -ExecutionPolicy Bypass -File scripts/test.ps1 -Coverage     # with the 90% coverage check
powershell -ExecutionPolicy Bypass -File scripts/test.ps1 -Unit --filter-class "*KeybindsTests"   # one class
```

Or directly: `dotnet test --project tests/Roadie.Core.Tests` (add `-- --filter-method "*Hopo*"` and so on). Visual Studio, Rider and VS Code's C# Dev Kit run them too.

Formatting and code style: `dotnet format Roadie.slnx --verify-no-changes` (drop `--verify-no-changes` to fix). The build treats warnings as errors and runs the .NET analyzers, so `dotnet build Roadie.slnx` catches the rest.

## Layers

| Layer | Project | What it covers | Speed |
|---|---|---|---|
| Unit | `tests/Roadie.Core.Tests` | Each part of Roadie.Core on its own: INI and text decoding, song folders and the scanner, chart parsing (`.chart`, MIDI reader, `.mid`, tempo map, the same song in both formats parsing the same), settings, keybinds, the menus, and `RoadieApp` with the exact log lines players see. Mostly against an in-memory file system; a few against real temp folders, including non-ASCII names. | ~3 s |
| Fuzz | `tests/Roadie.Core.Tests/FuzzTests.cs` | Random, generated and mutated input must never crash the INI, `settings.ini`, key name, `.chart` or MIDI parsers or the scanner, and must give well-formed results; generated INI and settings files must round-trip | ~1 s |
| E2E | `tests/Roadie.E2E.Tests` | Both release zips built with `package.ps1`, checked entry by entry, extracted and booted; bad MelonLoader downloads rejected; the installer run silently against fake game installs (Windows, needs Inno Setup); `dev-install.ps1` run against fake game installs (Windows); `Roadie.dll` checked against the installed game's generated assemblies (when the game is set up) | ~1 min |
| In-game | not automated yet | The real game with real MelonLoader | manual |

"Booted" means Roadie.Core started the way the mod starts it, with its data in the extracted folder's `UserData\Roadie`, finding a song copied in. The E2E tests also check that `Roadie.dll` is a single assembly built against MelonLoader with the release version stamped in. Loading it in MelonLoader itself is the in-game checklist's job.

### Chart tests

`tests/Roadie.Core.Tests/Support/MidiWriter.cs` builds MIDI files from a readable list of events, so `.mid` tests say exactly what's in the file instead of checking in binary blobs. The one binary fixture, `tests/fixtures/Songs/Good Song/notes.mid`, is defined in `FixtureFileTests.cs`, and a test checks the file still matches that definition. To change it, edit the definition and run the test with `ROADIE_WRITE_FIXTURES=1`.

`tests/fixtures/Songs/Chart Only` is a Moonscraper-style folder with only `notes.chart` and audio. The real charts people share are copyrighted, so they can't be checked in. Check them locally instead:

```powershell
dotnet run --project tools/Roadie.Inspect -- "C:\Users\<you>\Documents\Clone Hero\Songs\<pack>"   # every song in a folder
dotnet run --project tools/Roadie.Inspect -- "<one song folder>" --notes                          # plus every Expert note
```

It prints what Roadie reads from each song (instruments, note counts, HOPOs, taps, cymbals, star power, tempo changes, sections) and why any were skipped, and exits with 1 if anything failed. A Clone Hero library of 1,428 songs (`.chart` and `.mid`, nested packs, UTF-16 files, non-ASCII folder names) scans in about 0.4 seconds and every chart parses.

### Release zip tests

`PackageTests.cs` builds both release zips once per run with a small fake MelonLoader zip, so it runs offline. It checks the exact contents of each zip, that MelonLoader's files are shipped unmodified, and that a checksum mismatch or a malformed MelonLoader zip stops the build. Set `ROADIE_NETWORK_TESTS=1` to also build with the real MelonLoader download (CI does this on Linux).

### Installer tests

`InstallerTests.cs` builds a test installer (fake MelonLoader, its own AppId, no Add/Remove Programs entry) and runs silent installs into fake game folders: fresh install, existing MelonLoader, refusing bad folders and another tool's `version.dll`, upgrades, uninstalling, and finding the game through fake Steam and Epic setups. Windows only, and needs Inno Setup 6; skipped otherwise.

### dev-install tests

`DevInstallTests.cs` runs `scripts/dev-install.ps1` with `-NoBuild` and a test `local.props` path, so it never touches the repo's own `local.props` or a real game: installing MelonLoader, finding the game through Steam and Epic, refusing another tool's `version.dll`, `-Remove`, and that a build with the game folder set copies `Roadie.dll` into `Mods`.

### Game API tests

`GameApiTests.cs` checks the parts of `Roadie.dll` that nothing else can: every Unity type and member it references (through the stand-ins in `src/GameApi`) must exist in the game's generated assemblies with the same signature, `Rect`, `Color` and `Vector2` must have the game's field layout, the stand-ins' assembly versions must be ones the game has, and every game method Roadie patches by name (`GameNames`) must exist and take no by-reference parameters (patching those crashes the game). It needs a game MelonLoader has run in, found through `local.props` (written by `dev-install.ps1`) or `ROADIE_GAME_DIR`; without one those tests are skipped. One test runs everywhere: the stand-in versions don't follow the release version. Run them after every game update.

### Fuzz tests

Each run uses a new seed. A failure names it, so it can be replayed:

```powershell
$env:ROADIE_TEST_SEED = 1796841690; $env:ROADIE_FUZZ_ITERATIONS = 20000
dotnet test --project tests/Roadie.Core.Tests -- --filter-class "Roadie.Tests.FuzzTests"
```

When the fuzzer finds something, fix it and add the failing input as a named regression test next to the other tests for that code.

## Rules

- **Every bug fix gets a regression test** that fails without the fix.
- **Line coverage of Roadie.Core stays at or above 90%** (CI enforces it; currently over 99%). The mod project itself (`src/Roadie`) needs the game, so keep logic out of it and in Roadie.Core.
- **Tests prove they can fail.** When adding a test, briefly break the code it covers and check that the test fails.
- **One bad song must never break the mod.** Anything that reads player files needs a test for malformed input.
- **Messages are part of the behavior.** Players act on what Roadie logs, so tests check log lines and menu messages word for word.
- **No game files in tests.** Fixtures are made-up songs with empty audio files.

## CI

`.github/workflows/ci.yml` runs on every push and pull request:

- **lint**: `dotnet format --verify-no-changes` and a Release build with warnings as errors
- **test-linux**: all tests with coverage (90% minimum), plus extra fuzzing with a fresh seed; the coverage report is uploaded as an artifact
- **test-windows**: all tests on Windows with Windows PowerShell 5.1, the platform players use, including the installer and dev-install tests
- **release**: only on `v*` tags, and only if everything above passed. Builds the zips and the installer on Windows and attaches them to a GitHub release

## In-game tests

These need the real game, so for now they're a manual checklist. Once the hooks exist, the plan is a self-test mode that runs these checks inside the game and writes results to a file, plus a script that launches the game, waits for the file and reports.

Manual checklist for each release:

- [ ] MelonLoader loads and `MelonLoader\Latest.log` shows `[Roadie] Roadie <version> loaded`
- [ ] `UserData\Roadie\settings.ini` is created on first run with every setting listed
- [ ] Songs in `UserData\Roadie\Songs` are found; broken ones are listed with a reason
- [ ] The rescan key (F7) rescans after adding or removing a song while the game runs, and does nothing while another window is in front
- [ ] A rescan key changed in `settings.ini` works after a rescan; a bad one is reported in the log
- [ ] Song folders listed in `settings.ini` are scanned, including folders with non-ASCII names
- [ ] Rescanning a big library (1,000+ songs) doesn't stall the game (it runs in the background)
- [ ] **Roadie Settings** is in the main menu between Settings and Quit Game, is purple but otherwise looks like the other buttons, all the buttons fit in the panel, and the preview panel describes it while it's selected
- [ ] The game stays up for a few minutes at the main menu, with input from the keyboard, a gamepad and a guitar
- [ ] Roadie Settings opens from the menu, and works and closes with the keyboard; the game's menu doesn't move or open anything while it's open, or when closing it
- [ ] Song Folders: add a folder with the folder window, change it, remove it (asks first), rescan; song counts and "folder not found" show; `settings.ini` matches
- [ ] Keybinds: change the rescan key (with Ctrl/Shift/Alt), Esc cancels, Enter is refused with a reason, clear it, put it back, reset all; F7 doesn't fire while the screen is open
- [ ] Keybinds: the game's keys are listed and match its defaults; a changed guitar, drums or menu key works in the game straight away and after a restart, the old one doesn't, and the game's button hints show it; clear, default and reset all work
- [ ] Keybinds: an alternative key works alongside the main one, straight away and after a restart, and stops when cleared
- [ ] Roadie Settings works with only a guitar (strum, Green, Red, Yellow, Blue, Orange; not the Windows folder picker) and with only the mouse (rows, keys, tabs, footer, wheel), and the footer names the buttons of the one used last
- [ ] With Roadie Settings open, neither the keyboard, the mouse, a gamepad nor a guitar moves or presses anything behind it
- [ ] Roadie Settings looks right at 1280x720, 1920x1080 and 2560x1440, and in windowed mode
- [ ] The FPS counter appears in the top left when turned on in the Display tab, in menus and during songs, and goes away when turned off; it's still on after a restart
- [ ] Updates: a release build older than the latest release says so in the log, the main menu and Roadie Settings; **Get Roadie** opens the download page; with the check off, or without internet, the game starts normally
- [ ] Custom songs appear in Quickplay's song list with their details, album art and preview, next to the game's own songs; every sort order, the filters and searching work, and genre names are readable
- [ ] After a rescan, opening Quickplay's song list again shows the changes, without a restart
- [ ] A custom song plays on guitar, bass and drums with correct audio and chart sync, also after pausing, restarting and in practice mode; the results screen shows and leads back to the list
- [ ] A song with split drum stems, and one over 10 minutes, stay in sync to the end
- [ ] The log says the game is offline when a custom song starts and back online when it ends, including after quitting halfway; one of the game's own songs works normally afterwards
- [ ] Custom songs aren't listed in online rooms
- [ ] The game still works normally with Roadie installed and no songs
- [ ] Online (once implemented): two players with the same custom song can play it together
- [ ] Online (once implemented): a player missing the song gets a clear message, not a crash or desync
- [ ] Custom songs never submit scores to the official leaderboards
