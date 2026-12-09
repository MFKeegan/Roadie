# Roadie

Unofficial custom song loader (and potential modding API?) for **[Stage Tour](https://stagetour.com/)**. Play songs charted in [Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor) in-game.

Don't have the game yet? Get it from the [official site](https://stagetour.com/) or on [Steam](https://store.steampowered.com/app/4452700/STAGE_TOUR/).

> [!WARNING]
> **Roadie is in early development and isn't usable yet.** Work on the loader starts with the game's PC release. Watch or star this repo to get notified when the first release is out.

> [!NOTE]
> **The current code is built on an educated guess about the engine.** Stage Tour appears to run on Unreal Engine, so Roadie is set up as a [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) mod. We won't know for sure until we can look at the released game. If the guess is wrong, the project's structure and requirements will change.

## What Roadie will do

- **Load custom songs** into Stage Tour alongside the built-in setlist.
- **Use existing Moonscraper songs as they are.** Drop a song folder in and play. No converting, no re-charting.
- **Play custom songs online** with friends who have the same song. *(Planned: depends on how the game's multiplayer works.)*

Roadie doesn't include charting tools. Make or edit charts in Moonscraper Chart Editor.

## Requirements

- Stage Tour on **PC** (Steam or Epic Games Store). Console versions (PS5, Xbox Series, Switch 2) are not supported.

That's it. Roadie runs on [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS), an Unreal Engine mod loader, and the main download already includes it.

## Installation

> [!NOTE]
> There's no release yet. These are the steps the first release will use.

Each release has two downloads:

| Download | Use it if |
|---|---|
| `Roadie-<version>.zip` | You don't have UE4SS installed. **Most players want this one.** It includes UE4SS. |
| `Roadie-<version>-mod-only.zip` | You already use UE4SS for other mods. This one won't overwrite your UE4SS settings or mod list. |

1. Download the zip you need from the [Releases page](https://github.com/MFKeegan/Roadie/releases).
2. Find the game's folder: in Steam, right-click Stage Tour → **Manage** → **Browse local files**.
3. Open the game's project folder, then `Binaries\Win64` (the folder with the game's `-Win64-Shipping.exe`).
4. Extract the zip there, so that `ue4ss` ends up next to the `.exe`.
5. Put your songs in `ue4ss\Mods\Roadie\Songs` and start the game. Songs you already have elsewhere, like your Clone Hero `Songs` folder, can stay there: list the folder in `ue4ss\Mods\Roadie\settings.ini` (see [your own song folders](docs/song-format.md#your-own-song-folders)). Once the game is out, a **Roadie Settings** menu in the game will do this for you.

To uninstall, delete `ue4ss\Mods\Roadie`. That also deletes any songs in its `Songs` folder; song folders elsewhere that you added in `settings.ini` aren't touched. If you used the main download and have no other UE4SS mods, delete `dwmapi.dll` and the `ue4ss` folder too.

> [!TIP]
> UE4SS loads through a `dwmapi.dll` file next to the game's exe. Some antivirus programs flag this kind of file even though it's harmless. If yours deletes it, add an exception for the game folder.

## Song format

Roadie loads Moonscraper song folders: a `notes.chart` (or `notes.mid`) and the audio files, plus a `song.ini` with the song's name and artist (optional with `notes.chart`, which can hold them itself). Song folders shared online usually already have everything. See [song format](docs/song-format.md) for the details.

## Your songs, your responsibility

Roadie doesn't include or download any songs. It only loads charts and audio you already have. Only use music you have the right to use, and don't share copyrighted audio through this project's issues or pull requests.

Mods can break after game updates. If Stage Tour updates and Roadie stops working, check this repo for a new release.

## Reporting problems

Open an [issue](https://github.com/MFKeegan/Roadie/issues) with your Roadie version, your Stage Tour version and store (Steam or Epic), and what went wrong.

## Contributing

Contributions are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) for how to get set up, what the project accepts, and how pull requests work.

## Credits

- **[UE4SS](https://github.com/UE4SS-RE/RE-UE4SS)** by the UE4SS team and contributors: the Unreal Engine scripting system and mod loader Roadie is built on. The main download includes it unmodified, under its MIT License.
- **[Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor)** by FireFox2000000 and contributors: the chart editor whose song folders Roadie loads. Not included with Roadie.

## Disclaimer

Roadie is an unofficial fan project. It is not affiliated with, endorsed by, or sponsored by RedOctane Games. "Stage Tour" and related names are trademarks of their respective owners.

## License

Roadie's code is released under the [MIT License](LICENSE). The license covers Roadie only, not Stage Tour or any songs you load with it.

The main download includes [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) (MIT License), unmodified. Its license is included at `ue4ss/LICENSE`.
