# Song format

Roadie loads existing songs charted in [Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor), in the folder layout those songs are usually shared in. Roadie doesn't create or edit charts.

> [!NOTE]
> How these songs map onto Stage Tour's own instruments and difficulties will be worked out once the game is out. The folder layout below won't change for players.

Put each song in its own folder inside `ue4ss/Mods/Roadie/Songs/`:

```
Songs/
  My Band - My Song/
    song.ini
    notes.chart        (or notes.mid)
    song.ogg           (full mix, or backing track when stems are present)
    guitar.ogg         (optional stems)
    bass.ogg
    drums.ogg
    vocals.ogg
    album.png          (ignored for now)
```

The folder name is the song's ID on your PC. Keep it unique.

For online play (planned), songs will likely be matched by their chart contents rather than folder names, so two players' copies of the same song match even if their folders are named differently.

## song.ini

Required. It holds the song's details:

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
| `name` | yes | Song title |
| `artist` | yes | |
| `album`, `genre`, `year` | no | |
| `charter` | no | `frets` is accepted too |
| `song_length` | no | Milliseconds |
| `preview_start_time` | no | Milliseconds |
| `diff_<instrument>` | no | Difficulty rating per instrument |

A folder saved straight from Moonscraper may have only `notes.chart` (which stores the song's details itself) and no `song.ini`. Roadie skips those for now and says why in the log. Reading the details from `notes.chart` instead is planned.

## Chart

`notes.chart` (Moonscraper's own format) or `notes.mid`. If both exist, `notes.mid` is used.

## Audio

`.ogg`, `.opus`, `.wav` or `.mp3`. Recognized file names:
`song`, `guitar`, `rhythm`, `bass`, `keys`, `vocals`, `vocals_1`, `vocals_2`, `drums`, `drums_1` to `drums_4`, `crowd`.
At least one is required. Other files (album art and so on) are ignored for now.
