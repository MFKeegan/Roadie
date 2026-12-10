# Song format

Roadie loads existing songs charted in [Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor), in the folder layout those songs are usually shared in. Roadie doesn't create or edit charts.

> [!NOTE]
> How these songs map onto Stage Tour's own instruments and difficulties will be worked out once the game is out. The folder layout below won't change for players.

Put each song in its own folder inside `UserData\Roadie\Songs\` in the game folder (the one with `StageTour.exe`):

```
Songs/
  My Band - My Song/
    song.ini           (optional with notes.chart)
    notes.chart        (or notes.mid)
    song.ogg           (full mix, or backing track when stems are present)
    guitar.ogg         (optional stems)
    bass.ogg
    drums.ogg
    vocals.ogg
    album.png          (ignored for now)
```

Song packs can keep songs in subfolders (for example `Songs/My Pack/Tier 1/My Song/`), up to 8 folders deep. A folder with a `song.ini`, `notes.chart` or `notes.mid` is a song; any other folder is searched for songs inside it.

The folder's path inside `Songs` is the song's ID on your PC.

## Roadie Settings

Roadie adds **Roadie Settings** to the game's main menu, between Settings and Quit Game. It has two tabs:

- **Song Folders**: Roadie's own `Songs` folder, then your other song folders with how many songs each one has (or why it can't be scanned). Choose **Add a song folder** to pick one in a Windows folder window, choose a folder to change it, or remove it (your songs stay where they are). Choose **Rescan songs** after adding, changing or removing songs.
- **Keybinds**: Roadie's keys. Choose one and press the new key (with Ctrl, Shift or Alt if you like), or clear it, or put it back to its usual key.

Use it with the same buttons as the game's menus (guitar, gamepad or keyboard) or with the keyboard:

| Button | Keyboard | Does |
|---|---|---|
| Up / Down | Up / Down | Move |
| Left / Right | Left / Right | Switch tab |
| Green | Enter | Choose |
| Red | Esc | Back, or close Roadie Settings |
| Yellow | Delete | Remove a folder, or clear a key |
| Blue | Backspace | Put a key back to its usual key |

Changes are saved to `UserData\Roadie\settings.ini` straight away. If a game update moves the main menu around, Roadie leaves the menu alone and says so in its log; you can still edit `settings.ini` by hand.

## Your own song folders

Songs can also stay where they already are, such as your Clone Hero `Songs` folder. Add those folders in [Roadie Settings](#roadie-settings), or list them in `UserData\Roadie\settings.ini`, which Roadie creates the first time it runs, then press F7 in the game to rescan.

```ini
[folders]
1 = C:\Users\You\Documents\Clone Hero\Songs
2 = E:\More Songs
```

Songs in these folders follow the same rules as in `Songs`, including song packs in subfolders. Use full paths. Each number is the folder's ID; keep it the same when you change a path. A folder can't be inside another one on the list, or inside Roadie's own `Songs` folder, since its songs would show up twice. Roadie's own `Songs` folder is always scanned. Upgrading Roadie never replaces `settings.ini`, and neither does uninstalling it. A folder whose path has a Windows setting name between `%` signs (like `%PATH%`) can't be scanned; rename it to remove the `%` signs.

## Keybinds

Change Roadie's keys in [Roadie Settings](#roadie-settings), or in the same `settings.ini`:

```ini
[keybinds]
rescan = F7
```

| Action | Default | What it does |
|---|---|---|
| `rescan` | `F7` | Rereads `settings.ini` and scans every song folder again |

A key can have `Ctrl+`, `Shift+` and `Alt+` in front, like `Ctrl+Shift+R`. Key names: `F1` to `F24`, `A` to `Z`, `0` to `9`, `Numpad0` to `Numpad9`, `NumpadPlus`, `NumpadMinus`, `NumpadMultiply`, `NumpadDivide`, `NumpadPeriod`, `Insert`, `Delete`, `Home`, `End`, `PageUp`, `PageDown`, `Pause`, `ScrollLock`, and the punctuation keys (`` ` `` `-` `=` `[` `]` `\` `;` `'` `,` `.` `/`). Leave the value empty for no key. Keys only work while the game window is in front.

Some keys can't be used, so a keybind never fires while you move around a menu or clashes with Windows or Steam: Escape, Enter, Space, Tab, Backspace and the arrow keys on their own, F12 (Steam screenshots), Shift+Tab (Steam overlay), Alt+F4, Alt+Tab and Alt+Enter. Two actions can't share a key. If a key in `settings.ini` can't be used, Roadie says why in its log and leaves that action without a key; Roadie Settings says why on the spot. Keybinds are off while Roadie Settings is open.

## Online play

For online play (planned), songs will likely be matched by their chart contents rather than folder names, so two players' copies of the same song match even if their folders are named differently.

## song.ini

Holds the song's details. It's required with `notes.mid`. With `notes.chart` it's optional: Roadie reads the details from the chart's `[Song]` section instead, which is what Moonscraper saves. When both have a value, `song.ini` wins.

```ini
[song]
name = My Song
artist = My Band
album = My Album
genre = Rock
year = 2026
charter = Your Name
song_length = 183000
preview_start_time = 45000
diff_guitar = 3
diff_bass = 2
diff_drums = 4
diff_vocals = 1
```

| Key | Required | Notes |
|---|---|---|
| `name` | yes* | Song title |
| `artist` | yes* | |
| `album`, `genre`, `year` | no | |
| `charter` | no | `frets` is accepted too |
| `song_length` | no | Milliseconds |
| `preview_start_time` | no | Milliseconds |
| `diff_<instrument>` | no | Difficulty rating per instrument |
| `delay` | no | Audio offset in milliseconds; replaces the chart's `Offset` |
| `hopo_frequency` | no | Natural HOPO distance in ticks |
| `eighthnote_hopo` | no | `True`: natural HOPOs up to an eighth note apart |
| `sustain_cutoff_threshold` | no | Sustains this many ticks or shorter become plain notes |
| `pro_drums` | no | `True`/`False`: treat drums as pro (cymbals) or not |
| `five_lane_drums` | no | `True`/`False`: 5-lane drums |

\* From `song.ini` or, failing that, `notes.chart`.

## Chart

`notes.chart` (Moonscraper's own format) or `notes.mid` (Rock Band / Clone Hero layout). If both exist, `notes.mid` is used.

Roadie reads charts the way Clone Hero and Moonscraper do:

| | `notes.chart` | `notes.mid` |
|---|---|---|
| Guitar, co-op guitar, bass, rhythm, keys (5-fret) | yes | yes |
| 6-fret guitar and bass | yes | yes |
| Drums: 4-lane, pro (cymbals), 5-lane, double kick, accents and ghosts | yes | yes |
| Easy, Medium, Hard, Expert | yes | yes |
| HOPOs (natural and forced), taps, open notes, sustains | yes | yes (opens via `ENHANCED_OPENS` or Phase Shift sysex) |
| Star power, solos, drum fills and rolls | yes | yes |
| Tempo and time signature changes | yes | yes |
| Sections | yes | yes |
| Vocals | lyrics and phrases | lyrics, pitches and phrases |

Natural HOPOs: a single note within 65/192 of a beat (`.chart`) or 170/480 of a beat (`.mid`) after a different note. On `.mid`, sustains shorter than a third of a beat are dropped, as in Clone Hero. `song.ini` can change all three (see above).

How these map onto Stage Tour's own instruments and difficulties will be worked out once the game is out. Parts Stage Tour doesn't have will be skipped.

## Audio

`.ogg`, `.opus`, `.wav` or `.mp3`. Recognized file names:
`song`, `guitar`, `rhythm`, `bass`, `keys`, `vocals`, `vocals_1`, `vocals_2`, `drums`, `drums_1` to `drums_4`, `crowd`.
At least one is required. Other files (album art and so on) are ignored for now.
