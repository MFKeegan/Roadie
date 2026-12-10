// Reads song folders outside the game (song packs in subfolders too) and prints what
// Roadie gets from them: a quick way to check real Moonscraper songs.
//
//   dotnet run --project tools/Roadie.Inspect -- "<Songs folder or one song folder>" [--notes]
//
// --notes also prints every Expert note.

using System.Diagnostics;
using System.Globalization;
using Roadie;
using Roadie.Charts;
using Roadie.Songs;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var showNotes = args.Contains("--notes");
var path = args.FirstOrDefault(a => a != "--notes");
if (path == null)
{
    Console.Error.WriteLine("usage: dotnet run --project tools/Roadie.Inspect -- \"<folder>\" [--notes]");
    return 2;
}

path = Path.GetFullPath(path.TrimEnd('/', '\\'));
if (!Directory.Exists(path))
{
    Console.Error.WriteLine("not a folder: " + path);
    return 2;
}

var fs = RealFileSystem.Instance;
var reader = new SongReader(fs);
List<Song> songs;
List<SongProblem> problems;
if (SongReader.ChartFiles.Any(c => File.Exists(Path.Combine(path, c))))
{
    var one = reader.Read(Path.GetFileName(path), path);
    songs = one.Ok ? new List<Song> { one.Unwrap() } : new List<Song>();
    problems = one.Ok ? new List<SongProblem>() : new List<SongProblem> { new(path, one.Error!) };
}
else
{
    var watch = Stopwatch.StartNew();
    (songs, problems) = new SongScanner(fs).Scan(path);
    Console.WriteLine($"Scanned {path} in {watch.ElapsedMilliseconds} ms: {songs.Count} song(s), {problems.Count} problem(s)");
    Console.WriteLine();
}

var failed = 0;
foreach (var song in songs)
{
    if (!Report(song))
    {
        failed++;
    }
}

foreach (var p in problems)
{
    Console.WriteLine($"SKIPPED {p.Folder}: {p.Reason}");
}

Console.WriteLine();
Console.WriteLine($"{songs.Count - failed} of {songs.Count} chart(s) parsed; {problems.Count} folder(s) skipped");
return failed == 0 && problems.Count == 0 ? 0 : 1;

bool Report(Song song)
{
    Console.WriteLine($"{song.Artist} - {song.Name}  [{song.Id}, {Path.GetFileName(song.Chart)}]");
    var watch = Stopwatch.StartNew();
    var result = reader.LoadChart(song);
    if (!result.Ok)
    {
        Console.WriteLine("  ERROR: " + result.Error);
        return false;
    }

    var chart = result.Unwrap();
    var first = chart.Tempos.Count > 0 ? chart.Tempos[0] : null;
    var last = chart.Tempos.Count > 0 ? chart.Tempos[^1] : null;
    Console.WriteLine($"  parsed in {watch.ElapsedMilliseconds} ms; resolution {chart.Resolution}; {chart.Tempos.Count} tempo change(s), "
        + $"first {first?.Bpm:0.0} BPM, last {last?.Bpm:0.0} BPM at {last?.Time:0.0}s; {chart.Sections.Count} section(s)");
    foreach (var (instrument, difficulties) in chart.Tracks.OrderBy(t => t.Key))
    {
        var parts = difficulties.OrderBy(d => d.Key).Select(d => $"{d.Key} {d.Value.NoteCount}{Detail(d.Value)}");
        var extra = "";
        if (difficulties.TryGetValue(Difficulty.Expert, out var expert))
        {
            extra = $"; Expert: {expert.StarPower.Count} star power, {expert.Solos.Count} solo(s)";
            if (instrument == Instrument.Drums)
            {
                extra += $"; {(expert.FiveLane ? "5-lane" : "4-lane")}{(expert.Pro ? " pro" : "")}";
            }
        }

        Console.WriteLine($"  {instrument,-12} {string.Join(", ", parts)}{extra}");
        if (showNotes && expert != null)
        {
            foreach (var c in expert.Chords)
            {
                Console.WriteLine($"      {c.Time,8:0.000}s  tick {c.Tick,-7} {string.Join("+", c.Lanes),-24} {c.Type}");
            }

            foreach (var d in expert.DrumNotes)
            {
                Console.WriteLine($"      {d.Time,8:0.000}s  tick {d.Tick,-7} {d.Lane,-24} {(d.Cymbal ? "cymbal" : "")}");
            }
        }
    }

    if (chart.Vocals is { } vocals)
    {
        Console.WriteLine($"  {"Vocals",-12} {vocals.Notes.Count} note(s), {vocals.Lyrics.Count} lyric(s), {vocals.Phrases.Count} phrase(s)");
    }

    return true;
}

static string Detail(Track t)
{
    var bits = new List<string>();
    var hopo = t.Chords.Count(c => c.Type == NoteType.Hopo);
    var tap = t.Chords.Count(c => c.Type == NoteType.Tap);
    var cymbal = t.DrumNotes.Count(d => d.Cymbal);
    if (hopo > 0) bits.Add($"{hopo} hopo");
    if (tap > 0) bits.Add($"{tap} tap");
    if (cymbal > 0) bits.Add($"{cymbal} cymbal");
    return bits.Count > 0 ? " (" + string.Join(", ", bits) + ")" : "";
}
