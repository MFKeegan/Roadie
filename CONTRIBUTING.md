# Contributing to Roadie

Thanks for helping out. Roadie is a small, unofficial project, so a bit of upfront agreement saves everyone time.

## What Roadie is (and isn't)

Roadie loads existing songs charted in [Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor) into Stage Tour on PC. It runs as a [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) Lua mod.

In scope:
- Loading Moonscraper song folders (see [docs/song-format.md](docs/song-format.md))
- Getting those songs into Stage Tour's song list and playing them correctly
- Online play with custom songs, when every player has the same song (planned; depends on how the game's multiplayer works)
- Making installation and troubleshooting easier for players
- Tests, CI and docs

Out of scope:
- Charting or chart-editing tools. Use Moonscraper for that.
- Console versions of the game
- Getting custom songs onto the game's official leaderboards
- Anything that gives an unfair advantage in online play

Not sure whether something fits? Open an issue and ask before writing code.

## Hard rules

These keep the project safe to host and share. Pull requests that break them will be closed.

- **No game files.** Don't commit or attach anything from Stage Tour: executables, `.pak`/`.utoc`/`.ucas` files, extracted assets, decompiled or disassembled code, or encryption keys.
- **No copyrighted music.** Test fixtures use made-up songs with empty audio files. Don't attach real songs to issues or pull requests.
- **Only your own work, or work under a compatible license.** Contributions are released under the project's [MIT License](LICENSE).

## Getting set up

1. Install [Lua 5.4](https://www.lua.org/) (on Windows: `winget install DEVCOM.Lua`).
2. Fork the repo and clone your fork.
3. Run the tests to check everything works:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/test.ps1
   ```

[docs/development.md](docs/development.md) explains the project layout and how to run the mod in the real game.

## Making a change

1. Create a branch from `main`.
2. Make your change, with tests. See [docs/testing.md](docs/testing.md). In short:
   - Every bug fix gets a test that fails without the fix.
   - Code that reads player files needs tests for malformed input. One bad song must never break the mod.
   - Coverage of `mod/` must stay at or above 90%.
3. Run the tests and the linter before pushing:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/test.ps1
   lua scripts/lint.lua
   ```
   (Lint needs luacheck; [docs/testing.md](docs/testing.md) has install steps.)
4. Open a pull request against `main`. Say what changed and why, and how you tested it. For anything in-game, say which game version and store (Steam or Epic) you tested on.

### What happens next

- CI runs lint and the tests on Linux and Windows. All checks must pass.
- A maintainer reviews the pull request. One approval is required to merge.
- `main` is protected: no direct pushes or force pushes.

## Style

- Follow `.editorconfig`: UTF-8, LF line endings, 4-space indents (2 for YAML, JSON and Markdown).
- Keep the mod dependency-free. It has to run inside UE4SS's Lua with only the standard library and the UE4SS API.
- Log through `roadie.log` with a clear message a player can act on.
- Keep user-facing text plain and short. Many players won't be technical.

## Reporting bugs

Open an [issue](https://github.com/MFKeegan/Roadie/issues) with:
- your Roadie version and which zip you installed (full or mod-only)
- your Stage Tour version and store (Steam or Epic)
- what you did, what you expected, and what happened
- the relevant part of `ue4ss\UE4SS.log` (lines starting with `[Roadie]`)
