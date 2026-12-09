# Song folder format (draft)

> [!NOTE]
> This is a draft. It follows the folder layout already common among custom rhythm game charts, so existing charts can be dropped in. It may change once we know what Stage Tour needs.

Put each song in its own folder inside `ue4ss/Mods/Roadie/Songs/`:

```
Songs/
  My Band - My Song/
    song.ini
    notes.mid          (or notes.chart)
    song.ogg           (full mix, or backing track when stems are present)
    guitar.ogg         (optional stems)
    bass.ogg
    drums.ogg
    vocals.ogg
```

The folder name is the song's ID. Keep it unique.

## song.ini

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

## Chart

`notes.mid` or `notes.chart`. If both exist, `notes.mid` is used.

## Audio

`.ogg`, `.opus`, `.wav` or `.mp3`. Recognized file names:
`song`, `guitar`, `rhythm`, `bass`, `keys`, `vocals`, `vocals_1`, `vocals_2`, `drums`, `drums_1` to `drums_4`, `crowd`.
At least one is required. Other files (album art and so on) are ignored for now.
