# Roadie

Unofficial custom song loader (and potential modding API?) for **[Stage Tour](https://stagetour.com/)**. Play songs charted in [Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor) in-game.

Don't have the game yet? Get it from the [official site](https://stagetour.com/) or on [Steam](https://store.steampowered.com/app/4452700/STAGE_TOUR/).

> [!WARNING]
> **Roadie is in early development and isn't usable yet.** It loads in the game and finds and reads your songs, but it can't put them in the game's song list yet. Watch or star this repo to get notified when the first release is out.

Stage Tour is a Unity game, so Roadie is a [MelonLoader](https://github.com/LavaGang/MelonLoader) mod.

## What Roadie will do

- **Load custom songs** into Stage Tour alongside the built-in setlist.
- **Use existing Moonscraper songs as they are.** Drop a song folder in and play. No converting, no re-charting.
- **Keep custom songs off the official leaderboards.** Scores on custom songs are never submitted.
- **Play custom songs online** with friends who have the same song. *(Planned: depends on how the game's multiplayer works.)*

Roadie doesn't include charting tools. Make or edit charts in Moonscraper Chart Editor.

## Requirements

- Stage Tour on **PC** (Steam or Epic Games Store). Console versions (PS5, Xbox Series, Switch 2) are not supported.

That's it. Roadie runs on [MelonLoader](https://github.com/LavaGang/MelonLoader), a Unity mod loader, and the installer and the full zip already include it. The first time the game starts with MelonLoader, it takes longer while MelonLoader sets itself up, and it may ask to install the .NET 6 runtime.

## Installation

> [!NOTE]
> There's no release yet. These are the steps the first release will use.

Each release has three downloads:

| Download | Use it if |
|---|---|
| `Roadie-Setup-<version>.exe` | You want it done for you. **Most players want this one.** It finds the game, installs MelonLoader if you don't have it yet, and adds Roadie to Add/Remove Programs. |
| `Roadie-<version>.zip` | You'd rather install by hand. It includes MelonLoader. |
| `Roadie-<version>-mod-only.zip` | You already use MelonLoader for other mods. This one only adds Roadie. |

### With the installer

1. Download `Roadie-Setup-<version>.exe` from the [Releases page](https://github.com/MFKeegan/Roadie/releases) and run it.
2. It finds Stage Tour through Steam or the Epic Games Launcher. If it picks the wrong folder, choose the folder with `StageTour.exe`.
3. If you already have MelonLoader, the installer leaves it as it is and only adds Roadie. It won't install over a different mod loader's `version.dll`.

To uninstall, use **Add or remove programs** in Windows. Your songs and `settings.ini` are kept. MelonLoader is removed only if the installer put it there.

### With a zip

1. Download the zip you need from the [Releases page](https://github.com/MFKeegan/Roadie/releases).
2. Find the game's folder: in Steam, right-click Stage Tour → **Manage** → **Browse local files**. It's the folder with `StageTour.exe`.
3. Extract the zip there, so that `Mods` and `UserData` end up next to `StageTour.exe`.

To uninstall, delete `Mods\Roadie.dll`. Your songs and settings in `UserData\Roadie` stay until you delete that folder too. If you used the full zip and have no other MelonLoader mods, delete `version.dll` and the `MelonLoader` folder as well.

### Adding songs

1. Put your songs in `UserData\Roadie\Songs` in the game folder and start the game.
2. Songs you already have elsewhere, like your Clone Hero `Songs` folder, can stay there. In the game's main menu, choose **Roadie Settings**, then **Add a song folder** and pick the folder. Roadie Settings also rescans your songs and changes Roadie's keys (see [Roadie Settings](docs/song-format.md#roadie-settings)).
3. Press **F7** in the game to rescan your songs after adding or removing some. You can change the key in Roadie Settings.

Roadie's messages show in the MelonLoader console window and in `MelonLoader\Latest.log`.

> [!TIP]
> MelonLoader loads through a `version.dll` file next to the game's exe. Some antivirus programs flag this kind of file even though it's harmless. If yours deletes it, add an exception for the game folder.

## Song format

Roadie loads Moonscraper song folders: a `notes.chart` (or `notes.mid`) and the audio files, plus a `song.ini` with the song's name and artist (optional with `notes.chart`, which can hold them itself). Song folders shared online usually already have everything. See [song format](docs/song-format.md) for the details.

## Your songs, your responsibility

Roadie doesn't include or download any songs. It only loads charts and audio you already have. Only use music you have the right to use, and don't share copyrighted audio through this project's issues or pull requests.

Mods can break after game updates. If Stage Tour updates and Roadie stops working, check this repo for a new release.

## Reporting problems

Open an [issue](https://github.com/MFKeegan/Roadie/issues) with your Roadie version, your Stage Tour version and store (Steam or Epic), what went wrong, and `MelonLoader\Latest.log` from the game folder.

## Contributing

Contributions are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) for how to get set up, what the project accepts, and how pull requests work.

## Credits

- **[MelonLoader](https://github.com/LavaGang/MelonLoader)** by LavaGang and contributors: the Unity mod loader Roadie is built on. The installer and the full zip include it unmodified, under the Apache License 2.0.
- **[Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor)** by FireFox2000000 and contributors: the chart editor whose song folders Roadie loads. Not included with Roadie.

## Disclaimer

Roadie is an unofficial fan project. It is not affiliated with, endorsed by, or sponsored by RedOctane Games. "Stage Tour" and related names are trademarks of their respective owners.

## License

Roadie's code is released under the [MIT License](LICENSE). The license covers Roadie only, not Stage Tour or any songs you load with it.

The installer and the full zip include [MelonLoader](https://github.com/LavaGang/MelonLoader) (Apache License 2.0), unmodified. Its license and notice are installed at `MelonLoader\Documentation\LICENSE.md` and `MelonLoader\Documentation\NOTICE.txt`.
