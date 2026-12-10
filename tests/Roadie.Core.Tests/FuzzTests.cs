using System.Globalization;
using System.Text;
using Roadie.Charts;
using Roadie.Input;
using Roadie.Settings;
using Roadie.Songs;
using Roadie.Tests.Support;
using static Roadie.Tests.Support.MidiWriter;

namespace Roadie.Tests;

/// <summary>Seeded random input for everything that reads files players or other tools
/// wrote. Nothing may throw, and whatever comes back must be well formed.
/// Each run uses a new seed; a failure names it, so set ROADIE_TEST_SEED to replay it.
/// ROADIE_FUZZ_ITERATIONS sets how hard each test tries (default 500).</summary>
public class FuzzTests
{
    private static readonly int Seed =
        int.TryParse(Environment.GetEnvironmentVariable("ROADIE_TEST_SEED"), out var s) ? s : Environment.TickCount;

    private static readonly int Iterations =
        int.TryParse(Environment.GetEnvironmentVariable("ROADIE_FUZZ_ITERATIONS"), out var n) && n > 0 ? n : 500;

    /// <summary>Runs <paramref name="body"/> once per iteration with its own seeded random,
    /// so one iteration can be replayed alone.</summary>
    private static void Run(int salt, Action<Random, int> body, int iterations = 0)
    {
        var rng = new Random(Seed + salt);
        for (var i = 0; i < (iterations > 0 ? iterations : Iterations); i++)
        {
            try
            {
                body(rng, i);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"ROADIE_TEST_SEED={Seed}, iteration {i}: {e.Message}", e);
            }
        }
    }

    private static string Show(string s) => s.Length > 400 ? s[..400] + "..." : s;

    private static string Show(byte[] b) => Convert.ToHexString(b.Length > 200 ? b[..200] : b);

    private static byte[] RandomBytes(Random r, int max)
    {
        var b = new byte[r.Next(max + 1)];
        r.NextBytes(b);
        return b;
    }

    private static string Pieces(Random r, string[] pieces, int max)
    {
        var sb = new StringBuilder();
        for (var i = r.Next(max + 1); i > 0; i--)
        {
            sb.Append(pieces[r.Next(pieces.Length)]);
        }

        return sb.ToString();
    }

    private static string Word(Random r, int min, int max, string alphabet = "abcdefghijklmnopqrstuvwxyz0123456789_")
    {
        var chars = new char[r.Next(min, max + 1)];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = alphabet[r.Next(alphabet.Length)];
        }

        return new string(chars);
    }

    /// <summary>Overwrites, inserts or deletes a few random bytes.</summary>
    private static byte[] Mutate(Random r, byte[] data)
    {
        var list = data.ToList();
        for (var k = r.Next(1, 5); k > 0; k--)
        {
            var pos = r.Next(Math.Max(list.Count, 1));
            switch (r.Next(3))
            {
                case 0 when list.Count > 0:
                    list[pos] = (byte)r.Next(256);
                    break;
                case 1:
                    list.InsertRange(Math.Min(pos, list.Count), RandomBytes(r, 4));
                    break;
                default:
                    if (list.Count > 0)
                    {
                        list.RemoveRange(pos, Math.Min(r.Next(1, 5), list.Count - pos));
                    }

                    break;
            }
        }

        return list.ToArray();
    }

    // ---- INI ---------------------------------------------------------------------------

    private static readonly string[] IniPieces =
        { "[", "]", "=", ";", "#", "\n", "\r\n", "\r", " ", "\t", "song", "name", "artist", "\uFEFF", "é", "%", "[song]", "=\n" };

    [Fact]
    public void Ini_never_throws_on_random_bytes()
    {
        Run(0, (r, _) =>
        {
            var input = RandomBytes(r, 200);
            try
            {
                Assert.NotNull(IniFile.Parse(input));
            }
            catch (Exception e)
            {
                throw new InvalidOperationException(e.Message + "\ninput: " + Show(input), e);
            }
        });
    }

    [Fact]
    public void Ini_values_from_ini_like_noise_are_always_trimmed()
    {
        Run(1, (r, _) =>
        {
            var input = Pieces(r, IniPieces, 60);
            var ini = IniFile.Parse(input);
            foreach (var value in ini.Global.Values.Concat(ini.Sections.Values.SelectMany(v => v.Values)))
            {
                Assert.True(value == value.Trim(), "untrimmed value in " + Show(input));
            }
        });
    }

    [Fact]
    public void Ini_round_trips_generated_files()
    {
        Run(2, (r, _) =>
        {
            var expected = new Dictionary<string, Dictionary<string, string>>();
            var lines = new List<string>();
            for (var sCount = r.Next(1, 5); sCount > 0; sCount--)
            {
                var section = Word(r, 1, 8);
                if (!expected.TryGetValue(section, out var keys))
                {
                    expected[section] = keys = new Dictionary<string, string>();
                }

                lines.Add("[" + section + "]");
                for (var k = r.Next(7); k > 0; k--)
                {
                    var key = Word(r, 1, 10);
                    var value = Word(r, 0, 20);
                    keys[key] = value;
                    var pad = new string(' ', r.Next(3));
                    lines.Add(pad + key + pad + "=" + pad + value + pad);
                    if (r.Next(5) == 0)
                    {
                        lines.Add("; " + Word(r, 0, 10));
                    }
                }
            }

            var text = string.Join(r.Next(2) == 0 ? "\n" : "\r\n", lines);
            var ini = IniFile.Parse(text);
            Assert.True(
                expected.Count == ini.Sections.Count && expected.All(e => ini.Sections.TryGetValue(e.Key, out var got)
                    && got.Count == e.Value.Count && e.Value.All(kv => got.TryGetValue(kv.Key, out var v) && v == kv.Value)),
                "did not round-trip:\n" + text);
        });
    }

    // ---- Settings ----------------------------------------------------------------------

    private static readonly string[] SettingsPieces =
    {
        "[folders]", "[keybinds]", "[general]", "rescan", "debug", "true", "Ctrl+", "Shift+", "Alt+", "F7", "F12", "+",
        "[", "]", "=", " = ", "\n", "\r\n", ";", "#", "\"", " ", "1", "2", "-3", "0x2", "1.5", "x",
        "D:", "\\", "/", "\\\\", "Songs", "é", "曲", "?", "|", ":", "\0", "\uFEFF",
    };

    /// <summary>Every folder kept must be a normalized, unique, non-overlapping path, and
    /// every keybind must be valid and unshared.</summary>
    private static void CheckSettings(UserSettings s, string input)
    {
        var ids = new HashSet<int>();
        for (var i = 0; i < s.Folders.Count; i++)
        {
            var f = s.Folders[i];
            Assert.True(f.Id >= 1 && ids.Add(f.Id), $"bad id {f.Id} from {Show(input)}");
            Assert.True(PathRules.Normalize(f.Path).Value == f.Path, $"path not normalized: {f.Path} from {Show(input)}");
            for (var j = i + 1; j < s.Folders.Count; j++)
            {
                var other = s.Folders[j].Path;
                Assert.False(PathRules.Contains(f.Path, other) || PathRules.Contains(other, f.Path), $"overlap {f.Path} from {Show(input)}");
            }
        }

        var keys = new HashSet<KeyCombo>();
        foreach (var action in Keybinds.Actions)
        {
            if (s.Keybinds.Get(action.Id) is { } key)
            {
                Assert.True(keys.Add(key), $"{key} used twice from {Show(input)}");
                Assert.True(KeyCombo.Parse(key.ToString()).Value == key, $"{key} doesn't parse back from {Show(input)}");
            }
        }
    }

    [Fact]
    public void Settings_from_random_text_are_always_valid()
    {
        Run(10, (r, _) =>
        {
            var text = Pieces(r, SettingsPieces, 60);
            var (s, problems) = UserSettings.Parse(text);
            CheckSettings(s, text);
            Assert.All(problems, p => Assert.False(string.IsNullOrWhiteSpace(p)));
        });
    }

    [Fact]
    public void Settings_round_trip_through_a_save()
    {
        const string nameChars = "abcdefghijklmnopqrstuvwxyz ABC0123_-.'()&,;=#é曲";
        var keyNames = Keys.Names.ToArray();
        Run(11, (r, _) =>
        {
            var s = new UserSettings { Debug = r.Next(2) == 0 };
            for (var f = r.Next(7); f > 0; f--)
            {
                var parts = new List<string> { (char)('A' + r.Next(26)) + ":" };
                for (var p = r.Next(5); p > 0; p--)
                {
                    parts.Add(Word(r, 1, 12, nameChars));
                }

                s.AddFolder(string.Join('\\', parts), null);
            }

            var combo = new KeyCombo(keyNames[r.Next(keyNames.Length)], r.Next(2) == 0, r.Next(2) == 0, r.Next(2) == 0);
            s.Keybinds.Set(Keybinds.Rescan, r.Next(8) == 0 ? null : combo);

            var text = s.Serialize();
            var (back, problems) = UserSettings.Parse(text);
            Assert.True(problems.Count == 0, string.Join("; ", problems) + "\n" + text);
            Assert.Equal(s.Folders, back.Folders);
            Assert.Equal(s.Debug, back.Debug);
            Assert.Equal(s.Keybinds.Get(Keybinds.Rescan), back.Keybinds.Get(Keybinds.Rescan));
            CheckSettings(back, text);
        });
    }

    [Fact]
    public void Key_combos_that_parse_print_and_parse_back()
    {
        string[] pieces = { "Ctrl", "Control", "Shift", "Alt", "+", " ", "F7", "f12", "A", "z", "9", "Num5", "PageUp", "Hyper", "", "++", "Esc" };
        Run(12, (r, _) =>
        {
            var text = Pieces(r, pieces, 6);
            var parsed = KeyCombo.Parse(text);
            if (parsed.Ok)
            {
                Assert.Equal(parsed.Value, KeyCombo.Parse(parsed.Value.ToString()).Value);
                Assert.NotEqual(0, parsed.Value.VirtualKey);
            }
            else
            {
                Assert.False(string.IsNullOrEmpty(parsed.Error), "no reason for " + text);
            }
        });
    }

    // ---- Charts ------------------------------------------------------------------------

    /// <summary>The parsed chart's shape: sorted, timed, nothing negative.</summary>
    private static void CheckChart(Result<ParsedChart> result, string input)
    {
        if (!result.Ok)
        {
            Assert.False(string.IsNullOrEmpty(result.Error), "failed without a reason: " + input);
            return;
        }

        var c = result.Unwrap();
        Assert.True(c.Resolution > 0, "bad resolution from " + input);
        var lastTime = double.NegativeInfinity;
        foreach (var t in c.Tempos)
        {
            Assert.True(t.Bpm > 0 && double.IsFinite(t.Bpm), "bad bpm from " + input);
            Assert.True(t.Time >= lastTime, "tempo times go backwards from " + input);
            lastTime = t.Time;
        }

        foreach (var (instrument, difficulties) in c.Tracks)
        {
            foreach (var (difficulty, track) in difficulties)
            {
                var where = $"{instrument}/{difficulty} from {input}";
                Assert.True(track.Chords.Count + track.DrumNotes.Count > 0, "empty track " + where);
                var last = -1L;
                foreach (var chord in track.Chords)
                {
                    Assert.True(chord.Tick >= last, "notes out of order " + where);
                    Assert.True(double.IsFinite(chord.Time) && chord.Time >= 0, "bad note time " + where);
                    Assert.True(chord.Lanes.Count > 0, "chord without lanes " + where);
                    Assert.True(chord.Length >= 0 && chord.EndTime >= chord.Time, "negative sustain " + where);
                    last = chord.Tick;
                }

                last = -1;
                foreach (var note in track.DrumNotes)
                {
                    Assert.True(note.Tick >= last, "drum notes out of order " + where);
                    Assert.True(double.IsFinite(note.Time) && note.Time >= 0, "bad drum time " + where);
                    last = note.Tick;
                }

                foreach (var p in track.StarPower.Concat(track.Solos).Concat(track.Fills).Concat(track.Rolls))
                {
                    Assert.True(p.EndTime >= p.Time, "phrase ends before it starts " + where);
                }
            }
        }
    }

    private static readonly string[] ChartPieces =
    {
        "[Song]", "[SyncTrack]", "[Events]", "[ExpertSingle]", "[HardDrums]", "[ExpertGHLGuitar]", "[ExpertDrums]",
        "{", "}", "\n", "\r\n", " = ", "N ", "S ", "E ", "B ", "TS ", "A ", "0", "1", "2", "5", "6", "7", "8", "32",
        "66", "192", "480", "-1", "99999999999999999999", "Resolution = ", "Offset = ", "\"section x\"", "\"lyric y\"",
        "\"phrase_start\"", "solo", "soloend", " ", "\t", "\uFEFF",
    };

    [Fact]
    public void Chart_reader_never_throws_on_random_bytes()
    {
        Run(20, (r, _) =>
        {
            var input = RandomBytes(r, 300);
            CheckChart(ChartReader.Parse(input), Show(input));
        });
    }

    [Fact]
    public void Chart_reader_never_throws_on_chart_like_noise()
    {
        Run(21, (r, _) =>
        {
            var input = Pieces(r, ChartPieces, 120);
            CheckChart(ChartReader.Parse(input), Show(input));
            Assert.NotNull(ChartReader.ReadMetadata(input));
        });
    }

    [Fact]
    public void Chart_reader_handles_generated_charts_with_any_notes()
    {
        Run(22, (r, _) =>
        {
            var lines = new List<string> { "[Song]", "{", "Resolution = " + r.Next(1, 961), "}", "[SyncTrack]", "{" };
            for (var i = r.Next(5); i > 0; i--)
            {
                lines.Add($"{r.Next(5001)} = B {r.Next(400001)}");
            }

            lines.Add("}");
            foreach (var name in new[] { "ExpertSingle", "ExpertDrums", "ExpertGHLBass" })
            {
                lines.Add("[" + name + "]");
                lines.Add("{");
                for (var i = r.Next(41); i > 0; i--)
                {
                    lines.Add($"{r.Next(5001)} = {(r.Next(4) == 0 ? "S" : "N")} {r.Next(71)} {r.Next(1001)}");
                }

                lines.Add("}");
            }

            var input = string.Join('\n', lines);
            CheckChart(ChartReader.Parse(input), Show(input));
        });
    }

    [Fact]
    public void Midi_reader_never_throws_on_random_bytes_or_a_random_body()
    {
        Run(23, (r, _) =>
        {
            var noise = RandomBytes(r, 200);
            CheckChart(MidChartReader.Parse(noise), Show(noise));
            var body = RandomBytes(r, 200);
            var file = Concat(Header(1, 1, r.Next(1, 961)), Chunk("MTrk", body));
            CheckChart(MidChartReader.Parse(file), Show(file));
        });
    }

    [Fact]
    public void Midi_reader_never_throws_on_mutated_valid_files()
    {
        Run(24, (r, _) =>
        {
            var events = new List<Ev> { new Name(0, r.Next(2) == 0 ? "PART GUITAR" : "PART DRUMS") };
            for (var i = r.Next(1, 31); i > 0; i--)
            {
                var tick = r.Next(4001);
                events.Add(r.Next(6) switch
                {
                    < 4 => new Note(tick, r.Next(58, 128), r.Next(601), r.Next(128)),
                    4 => new PhaseShift(tick, r.Next(4), r.Next(1, 5), r.Next(2) == 0),
                    _ => new Text(tick, "[ENHANCED_OPENS]"),
                });
            }

            var data = MidiWriter.File(r.Next(1, 961), new Ev[] { new SetTempo(0, r.Next(30, 301)) }, events.OrderBy(e => e.Tick).ToArray());
            CheckChart(MidChartReader.Parse(data), Show(data));
            var mutated = Mutate(r, data);
            CheckChart(MidChartReader.Parse(mutated), Show(mutated));
        });
    }

    // ---- Song scanning -----------------------------------------------------------------

    private static readonly string[] FileNames =
    {
        "song.ini", "notes.mid", "notes.chart", "song.ogg", "guitar.OGG", "drums_3.wav", "bass.mp3",
        "vocals.opus", "album.png", "README", "x.ogg", ".ogg", "song.", "SONG.INI",
    };

    private static readonly HashSet<string> SongLike = new(StringComparer.OrdinalIgnoreCase)
    {
        "song.ini", "notes.mid", "notes.chart", "song.ogg", "guitar.OGG", "drums_3.wav", "bass.mp3", "vocals.opus",
    };

    private static readonly string[] IniTexts =
    {
        "", "\uFFFF\0garbage", "[song]\nname = N\n", "[song]\nname = N\nartist = A\n", "[song]\nname =\nartist =\n",
        "[song]\nname = N\nartist = A\nyear = 19x9\nsong_length = -5\ndelay = abc\n",
    };

    [Fact]
    public void Scanner_puts_every_song_like_folder_in_exactly_one_list()
    {
        Run(30, (r, _) =>
        {
            var fs = new MemoryFileSystem();
            fs.AddDir(@"C:\Songs");
            var expected = 0;
            for (var f = r.Next(16); f > 0; f--)
            {
                var folder = @"C:\Songs\folder" + f.ToString(CultureInfo.InvariantCulture);
                fs.AddDir(folder);
                var songLike = false;
                for (var k = r.Next(7); k > 0; k--)
                {
                    var name = FileNames[r.Next(FileNames.Length)];
                    fs.AddFile(folder + "\\" + name, name.Equals("song.ini", StringComparison.OrdinalIgnoreCase) ? IniTexts[r.Next(IniTexts.Length)] : "");
                    songLike |= SongLike.Contains(name);
                }

                expected += songLike ? 1 : 0;
            }

            var (songs, problems) = new SongScanner(fs).Scan(@"C:\Songs");
            Assert.Equal(expected, songs.Count + problems.Count);
            Assert.Equal(songs.Count, songs.Select(x => x.Id).Distinct().Count());
            Assert.All(problems, p => Assert.False(string.IsNullOrEmpty(p.Reason)));
            Assert.All(songs, x => Assert.False(string.IsNullOrEmpty(x.Name)));
        }, Math.Max(Iterations / 5, 1));
    }
}
