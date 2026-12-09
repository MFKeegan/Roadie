# Roadie

Unofficial custom song loader and chart tools for **[Stage Tour](https://stagetour.com/)**. Bring your own charts and play them in-game.

Don't have the game yet? Get it from the [official site](https://stagetour.com/) or on [Steam](https://store.steampowered.com/app/4452700/STAGE_TOUR/).

> [!WARNING]
> **Roadie is in early development and isn't usable yet.** Work on the loader starts with the game's PC release. Watch or star this repo to get notified when the first release is out.

> [!NOTE]
> **The current code is built on an educated guess about the engine.** Stage Tour appears to run on Unreal Engine, so Roadie is set up as a [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) mod. We won't know for sure until we can look at the released game. If the guess is wrong, the project's structure and requirements will change.

## What Roadie will do

- **Load custom songs** into Stage Tour alongside the built-in setlist.
- **Chart tools** to help you build and check charts for your songs.

## Requirements

- Stage Tour on **PC** (Steam or Epic Games Store)
- [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS), the Unreal Engine mod loader Roadie runs on
- Console versions (PS5, Xbox Series, Switch 2) are not supported.

## Installation

There's no release yet. Install steps will be added here with the first release.

## Song format

Songs go in their own folders with a `song.ini`, a chart and audio files. See the [draft song format](docs/song-format.md).

## Your songs, your responsibility

Roadie doesn't include or download any songs. It only loads charts and audio you already have. Only use music you have the right to use, and don't share copyrighted audio through this project's issues or pull requests.

Mods can break after game updates. If Stage Tour updates and Roadie stops working, check this repo for a new release.

## Reporting problems

Open an [issue](https://github.com/MFKeegan/Roadie/issues) with your Roadie version, your Stage Tour version and store (Steam or Epic), and what went wrong.

## Contributing

See [docs/development.md](docs/development.md) for the project layout, running the mod locally, tests and releases.

## Disclaimer

Roadie is an unofficial fan project. It is not affiliated with, endorsed by, or sponsored by RedOctane Games. "Stage Tour" and related names are trademarks of their respective owners.

## License

Roadie's code is released under the [MIT License](LICENSE). The license covers Roadie only, not Stage Tour or any songs you load with it.
