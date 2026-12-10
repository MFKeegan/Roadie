# Roadie

Unofficial custom song loader (and potential modding API?) for **[Stage Tour](https://stagetour.com/)**. Play custom charts made in [Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor) or for Clone Hero in the game's Quickplay, and remap the game's keyboard controls.

Don't have the game yet? Get it from the [official site](https://stagetour.com/) or on [Steam](https://store.steampowered.com/app/4452700/STAGE_TOUR/).

> [!WARNING]
> **Roadie is in early development and has no release yet.** Playing custom charts is built but still has to be tested in the game. Watch or star this repo to get notified when the first release is out.

Stage Tour is a Unity game, so Roadie is a [MelonLoader](https://github.com/LavaGang/MelonLoader) mod.

## Features

**Custom charts**

- **Your songs in Quickplay**, listed next to the game's own, with album art, previews and difficulty ratings.
- **Existing charts work as they are.** Both `notes.chart` and `notes.mid` are read. No converting, no re-charting.
- **Lead guitar, bass/rhythm and drums**, on every difficulty the chart has.
- **Kept off the official leaderboards.** Scores on custom songs are never submitted.

**Quality of life**

- **Roadie Settings in the main menu**, so you don't have to edit files. It works with a keyboard, a guitar or the mouse.
- **Remap the game's keyboard controls**: menus, guitar, drums and more, each with an optional second key.
- **Use the song folders you already have**, wherever they are on your PC, including song packs.
- **Rescan without restarting**: press F7 after adding or removing songs.
- **Update notices** when there's a newer Roadie.

**Planned:** playing custom songs online with friends who have the same song, if the game's multiplayer allows it.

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

## Custom charts

### Adding songs

1. Put each song's folder in `UserData\Roadie\Songs` in the game folder. To use songs you keep somewhere else, open **Roadie Settings** in the main menu, choose **Add a song folder** and pick the folder.
2. Choose **Rescan songs**, or press **F7** in the game. Songs are also scanned each time the game starts.
3. Open **Quickplay** and pick a song. If the song list was already open, leave it and open it again.

### What a song needs

```
My Band - My Song/
  notes.chart     or notes.mid
  song.ogg        the audio: .ogg, .mp3 or .wav, as one file or separate stems
  song.ini        name, artist and so on (optional with notes.chart)
  album.png       optional, or album.jpg
```

Song folders shared online usually already have everything. See [song format](docs/song-format.md) for every file and setting Roadie reads.

### What works in the game

| | |
|---|---|
| **Parts** | 5-fret lead guitar, bass or rhythm guitar, drums |
| **Not yet** | Vocals, keys and 6-fret parts, `.opus` audio, lip sync, light shows made for the song |
| **Online** | Custom songs aren't listed in online rooms |
| **Progress** | Custom songs don't count towards leaderboards, stats, unlocks or achievements |

The game goes into its own offline mode while a custom song plays, so no score is sent, and back online when the song ends.

If a song is missing from the list, `MelonLoader\Latest.log` in the game folder names it and says why. Two copies of the same chart are listed once.

## Roadie Settings

Choose **Roadie Settings** in the main menu, between Settings and Quit Game. Changes are saved straight away.

| Tab | What you can do |
|---|---|
| **Song Folders** | Add, change and remove song folders, see how many songs each one has, and rescan |
| **Keybinds** | Change Roadie's rescan key and the game's keyboard controls |
| **Updates** | See your version, check for a newer one, and turn the automatic check on or off |

| Keyboard | Guitar | Does |
|---|---|---|
| Up / Down | Strum | Move |
| Left / Right | Orange (right only) | Switch tab, or move between a key and its alternative |
| Enter | Green | Choose |
| Esc | Red | Back, or close |
| Delete | Yellow | Remove a folder, or clear a key |
| Backspace | Blue | Put a key back to its default |

With a mouse, click a row to select it and click it again to change it. Picking a folder opens a Windows window, which needs a mouse or keyboard.

### Keybinds

- **To change a key**, choose it and press the new one. If another control in the same group already uses that key, the two swap.
- **Every key can have an alternative**, which works alongside the main one. It's empty until you set it.
- **To undo changes**, put back one key's default or choose **Reset all keybinds**.

Only keyboard keys can be changed, not guitar, gamepad or MIDI drum buttons. The game's own files aren't touched: your keys are kept in Roadie's `settings.ini`.

### Updates

Roadie asks GitHub for a newer version when the game starts, and tells you in the main menu and Roadie Settings if there is one. It never downloads or installs anything itself.

### settings.ini

Everything here is also in `UserData\Roadie\settings.ini`, if you'd rather edit it by hand. Press F7 in the game to apply your edits. See [song format](docs/song-format.md#your-own-song-folders) for what goes in it.

## Troubleshooting

Roadie's messages show in the MelonLoader console window and in `MelonLoader\Latest.log`.

> [!TIP]
> MelonLoader loads through a `version.dll` file next to the game's exe. Some antivirus programs flag this kind of file even though it's harmless. If yours deletes it, add an exception for the game folder.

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
