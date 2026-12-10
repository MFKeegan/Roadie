# Roadie

Unofficial custom song loader (and potential modding API?) for [Stage Tour](https://stagetour.com/). If you have a folder full of Clone Hero or [Moonscraper](https://github.com/FireFox2000000/Moonscraper-Chart-Editor) charts, point Roadie at it and they show up in Quickplay.

**[Download the latest release](https://github.com/MFKeegan/Roadie/releases/latest)**

It's still early, so expect some bugs. If you hit one, [open an issue](https://github.com/MFKeegan/Roadie/issues).

## What it does

- Adds your songs to the Quickplay list next to the official ones. No converting needed.
- Plays lead guitar, bass/rhythm and drums charts, from `notes.chart` or `notes.mid`.
- Lets you remap the game's keyboard controls, with a second key for each if you want one.
- Adds a Roadie Settings menu to the main menu for song folders and keybinds. You can use it with a guitar.
- Has an optional FPS counter.

Vocals, keys, 6-fret and `.opus` audio don't work yet, and neither does playing custom songs online. Online is planned, if the game's multiplayer allows it.

Custom songs never go on the official leaderboards. Roadie puts the game in offline mode while you play one, then puts it back online when the song ends. They don't count towards stats, unlocks or achievements either.

## Installing

You need Stage Tour on PC, from Steam or Epic. Consoles aren't supported.

Grab `Roadie-Setup-<version>.exe` from the [releases page](https://github.com/MFKeegan/Roadie/releases/latest) and run it. It finds the game and installs [MelonLoader](https://github.com/LavaGang/MelonLoader) (the mod loader Roadie runs on) if you don't have it. Windows might complain because the installer isn't signed. Click "More info", then "Run anyway".

The first launch afterwards is slow while MelonLoader sets itself up, and it may ask to install the .NET 6 runtime.

<details>
<summary>Installing from a zip instead</summary>

Use `Roadie-<version>.zip`, or `Roadie-<version>-mod-only.zip` if you already have MelonLoader. Extract it into the game folder, the one with `StageTour.exe` in it. On Steam, right-click the game, then Manage > Browse local files.

To uninstall, delete `Mods\Roadie.dll`. If you don't use any other mods, you can delete `version.dll` and the `MelonLoader` folder too.

</details>

If you used the installer, uninstall Roadie from Windows settings like any other program. Your songs and settings are kept either way.

## Adding songs

In the main menu, go to Roadie Settings > Add a song folder and pick the folder your songs are in. Then choose Rescan songs, and open Quickplay. Song packs with folders inside folders are fine.

You can also drop songs into `UserData\Roadie\Songs` in the game folder. Press F7 to rescan whenever you add more.

A song is a folder with a chart (`notes.chart` or `notes.mid`), some audio (`.ogg`, `.mp3` or `.wav`) and usually a `song.ini`. Most charts you download are already set up like this. The [song format docs](docs/song-format.md) have the full details, plus the menu controls and everything you can change in `settings.ini`.

## If something's wrong

**A song isn't showing up.** Look in `MelonLoader\Latest.log` in the game folder. It lists every song Roadie skipped and why.

**Roadie doesn't load at all.** Check that `version.dll` is still next to `StageTour.exe`. Some antivirus programs delete it because of how mod loaders work. If yours did, add an exception for the game folder and reinstall.

**It broke after a game update.** That can happen with mods. Check for a new release. Roadie also tells you in the main menu when there's one.

For anything else, open an [issue](https://github.com/MFKeegan/Roadie/issues) with your Roadie version, whether you're on Steam or Epic, and your `Latest.log`.

## Contributing

Pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) covers getting set up.

Roadie doesn't come with any songs, and please don't post copyrighted audio in issues or pull requests. There are no charting tools in here either. Use Moonscraper for that.

## Credits and license

Roadie is built on [MelonLoader](https://github.com/LavaGang/MelonLoader) by LavaGang. The installer and full zip include an unmodified copy under the Apache License 2.0, with its license and notice in `MelonLoader\Documentation`. Thanks also to FireFox2000000 and everyone who works on [Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor).

Roadie's own code is [MIT licensed](LICENSE).

This is a fan project. It isn't affiliated with or endorsed by RedOctane Games, and Stage Tour is their trademark.
