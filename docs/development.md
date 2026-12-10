# Development

Roadie is a [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) Lua mod. Stage Tour appears to be an Unreal Engine game (an educated guess until we can inspect the released files), and UE4SS loads into Unreal games to run Lua scripts that can hook game functions. If the engine turns out to be different, this layout will change.

## Layout

```
mod/Roadie/            the mod as it's installed (ue4ss/Mods/Roadie/)
  enabled.txt          tells UE4SS to load it
  Scripts/main.lua     entry point
  Scripts/roadie/      modules (settings, song scanning, chart parsing, game hooks)
  Songs/               where players put songs
  settings.ini         the player's own song folders; written by Roadie, not in the repo or releases
installer/Roadie.iss   Windows installer (Inno Setup)
tests/                 unit, fuzz and e2e tests, the test framework and the fake UE4SS
scripts/package.ps1    builds the release zips
scripts/build-installer.ps1  builds the installer
scripts/test.ps1       runs the tests (scripts/lint.lua runs luacheck)
scripts/inspect-songs.lua  parses song folders outside the game and prints what Roadie reads
docs/                  song format and these notes
```

What works now: scanning and validating song folders (Roadie's own plus the player's, including song packs), saving the player's folders to `settings.ini`, parsing charts (`notes.chart` and `notes.mid`), logging, and an F7 rescan key.
Not done yet: `Scripts/roadie/hooks.lua`, which adds songs to the game, hands it their chart and audio, and adds the Roadie Settings menu. That needs the game's internals.

## Song folders and settings

| Module | Does |
|---|---|
| `app.lua` | Roadie's running state: loads settings, scans every song folder (`app:rescan()`), holds the song list |
| `settings.lua` | The player's song folders: checks and cleans up paths, reads and writes `settings.ini` |
| `settings_menu.lua` | The Roadie Settings menu's actions, without the UI: `folders()`, `add_folder(path)`, `edit_folder(id, path)`, `remove_folder(id)`, `rescan()` |
| `dirs.lua` | Lists folders outside the game (with `dir`), in the same shape as UE4SS's `IterateGameDirectories()` |
| `gamedirs.lua` | Finds the mod's own folder through `IterateGameDirectories()` |

Roadie's own `Songs` folder has id 0 and is always scanned. The player's folders have ids 1 and up, and their songs get ids like `2:Pack/Song`. Menu actions save `settings.ini` straight away and return `{ ok, message }` for the menu to show; songs change on the next rescan. Every rescan rereads `settings.ini`, so hand edits apply after pressing F7.

The menu itself waits for launch: it needs a way to add a main menu entry and a screen, and a way to pick a folder. See the TODOs in `hooks.lua`.

## Chart parsing

| Module | Does |
|---|---|
| `songs.lua` | Finds songs; `songs.load_chart(song)` reads and parses one |
| `chart.lua` | `notes.chart` → parsed chart |
| `midi.lua` | Reads Standard MIDI Files into raw events |
| `midchart.lua` | `notes.mid` → parsed chart (Rock Band / Clone Hero note layout) |
| `notes.lua` | Shared by both: groups chords, works out strum/HOPO/tap, times notes and phrases |
| `timing.lua` | Tempo map: ticks to seconds |

Charts are parsed when a song is loaded, not during the scan, so a big songs folder still scans quickly. A typical chart parses in 10 to 50 ms. To see what Roadie reads from real songs on your PC, run `lua scripts/inspect-songs.lua "<folder>"` (see [testing](testing.md#chart-tests)).

`songs.load_chart(song)` returns the same shape for both formats, or `nil` and a reason:

```lua
{
  format = "chart" | "mid",
  resolution = 192,            -- ticks per beat
  metadata = { name, artist, ... },  -- .chart's [Song]; empty for .mid
  offset_ms = 0,               -- song.ini delay, else .chart Offset
  tempos = { { tick, bpm, time } },
  time_signatures = { { tick, numerator, denominator, time } },
  sections = { { tick, time, name } },
  events = { { tick, time, text } },   -- other global events
  tracks = {
    -- guitar, guitar_coop, bass, rhythm, keys, ghl_guitar, ghl_bass, ghl_rhythm, ghl_coop, drums
    guitar = {
      expert = {               -- easy, medium, hard, expert; only those with notes
        notes = { {
          tick, time,
          lanes = { "green", "red" },   -- 5-fret: open green red yellow blue orange
                                        -- 6-fret: open w1 w2 w3 b1 b2 b3
          lengths = { green = 480, red = 480 },  -- sustain per lane, in ticks
          length, end_time,             -- longest sustain
          type = "strum" | "hopo" | "tap",
        } },
        star_power = { { tick, length, time, end_time } },
        solos = { ... },
      },
    },
    drums = {
      expert = {
        notes = { { tick, time, lane, cymbal, accent, ghost, double_kick } },
                 -- lane: kick red yellow blue green (4-lane) or kick red yellow blue orange green (5-lane)
        pro = true, five_lane = false,
        star_power = { ... }, solos = { ... }, fills = { ... },
        rolls = { { tick, length, time, end_time, double } },
      },
    },
  },
  vocals = {                   -- nil without lyrics or sung notes
    notes = { { tick, time, length, end_time, pitch, lyric } },  -- .mid only
    lyrics = { { tick, time, text } },
    phrases = { { tick, length, time, end_time } },
  },
}
```

Times are in seconds from the start of the chart. `offset_ms` isn't applied to them; that happens when the chart is synced to the audio.

## Running locally

1. Install [UE4SS 4.0.0](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0) into `<Stage Tour>\<Project>\Binaries\Win64\` (next to the `-Win64-Shipping.exe`).
2. Link this repo's mod folder into UE4SS so edits apply on game restart (run as admin, or with Developer Mode on):
   ```powershell
   New-Item -ItemType SymbolicLink -Path "<...>\Binaries\Win64\ue4ss\Mods\Roadie" -Target "D:\Projects\Roadie\mod\Roadie"
   ```
3. Launch the game. Roadie logs to `ue4ss\UE4SS.log` and the UE4SS console, prefixed `[Roadie]`.

Test offline first. Online play with custom songs is planned, but until it's built and tested, keep modded songs out of online matches. Custom songs should never submit scores to the official leaderboards.

## Tests

Unit, fuzz and simulated end-to-end tests run in plain Lua 5.4 without the game:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/test.ps1
```

See [testing.md](testing.md) for the layers, the fake UE4SS runtime, coverage, lint and the in-game checklist. CI runs everything on every push and pull request.

## Releasing

Push a tag like `v0.1.0`. CI runs the tests, builds the release with `scripts/package.ps1`, and attaches both zips to a GitHub release:

- `Roadie-0.1.0.zip`: UE4SS plus Roadie, for most players
- `Roadie-0.1.0-mod-only.zip`: Roadie only, for players who already have UE4SS

### Installer (in progress, not published yet)

`scripts/build-installer.ps1` builds `dist/Roadie-Setup-<version>.exe` with [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`). It reuses the same checksum-verified files as the zips. The installer script is `installer/Roadie.iss`. It:

- finds Stage Tour through Steam (including secondary libraries) or Epic, and installs into the folder with the game's `-Win64-Shipping.exe`
- installs UE4SS only if it isn't already there, and refuses to overwrite another tool's `dwmapi.dll`
- keeps players' songs, `settings.ini` and `config.lua` edits on upgrade; uninstalling never deletes songs
- is unsigned for now, so Windows SmartScreen will warn about it

It isn't attached to GitHub releases yet.

UE4SS is pinned to one version in `scripts/package.ps1` (version, URL and SHA-256). The script downloads it, refuses to build if the checksum doesn't match, and caches it in `dist/cache`. To update UE4SS, change all three values, then test the new version in-game before releasing. To build locally:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Version 0.1.0
```
