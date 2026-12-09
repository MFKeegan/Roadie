# Development

Roadie is a [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) Lua mod. Stage Tour appears to be an Unreal Engine game (an educated guess until we can inspect the released files), and UE4SS loads into Unreal games to run Lua scripts that can hook game functions. If the engine turns out to be different, this layout will change.

## Layout

```
mod/Roadie/            the mod as it's installed (ue4ss/Mods/Roadie/)
  enabled.txt          tells UE4SS to load it
  Scripts/main.lua     entry point
  Scripts/roadie/      modules (song scanning, ini parsing, game hooks)
  Songs/               where players put songs
tests/                 unit, fuzz and e2e tests, the test framework and the fake UE4SS
scripts/package.ps1    builds the release zip
scripts/test.ps1       runs the tests (scripts/lint.lua runs luacheck)
docs/                  song format and these notes
```

What works now: scanning and validating the songs folder, logging, and an F7 rescan key.
Not done yet: `Scripts/roadie/hooks.lua`, which adds songs to the game and loads their chart and audio. That needs the game's internals.

## Running locally

1. Install [UE4SS 4.0.0](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0) into `<Stage Tour>\<Project>\Binaries\Win64\` (next to the `-Win64-Shipping.exe`).
2. Link this repo's mod folder into UE4SS so edits apply on game restart (run as admin, or with Developer Mode on):
   ```powershell
   New-Item -ItemType SymbolicLink -Path "<...>\Binaries\Win64\ue4ss\Mods\Roadie" -Target "D:\Projects\Roadie\mod\Roadie"
   ```
3. Launch the game. Roadie logs to `ue4ss\UE4SS.log` and the UE4SS console, prefixed `[Roadie]`.

Test offline. Don't use modded songs online or on leaderboards.

## Tests

Unit, fuzz and simulated end-to-end tests run in plain Lua 5.4 without the game:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/test.ps1
```

See [testing.md](testing.md) for the layers, the fake UE4SS runtime, coverage, lint and the in-game checklist. CI runs everything on every push and pull request.

## Releasing

Push a tag like `v0.1.0`. CI runs the tests, builds `Roadie-0.1.0.zip` with `scripts/package.ps1`, and attaches it to a GitHub release. To build locally:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Version 0.1.0
```
