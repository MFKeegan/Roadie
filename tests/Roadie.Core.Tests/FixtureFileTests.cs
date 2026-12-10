using Roadie.Tests.Support;
using static Roadie.Tests.Support.MidiWriter;

namespace Roadie.Tests;

/// <summary>The one binary fixture, tests/fixtures/Songs/Good Song/notes.mid, is made
/// here, so it's clear what's in it. To change it, edit <see cref="GoodSongMidi"/> and
/// run this test with ROADIE_WRITE_FIXTURES=1 to rewrite the file in the repo.</summary>
public class FixtureFileTests
{
    /// <summary>A short Expert guitar riff with star power and sections.</summary>
    internal static byte[] GoodSongMidi() => MidiWriter.File(
        480,
        new Ev[] { new Name(0, "Test Riff"), new SetTempo(0, 120), new TimeSig(0, 4, 2) },
        new Ev[] { new Name(0, "EVENTS"), new Text(0, "[section Intro]"), new Text(1920, "[section Riff]") },
        new Ev[]
        {
            new Name(0, "PART GUITAR"),
            new Note(0, 96), new Note(240, 97), new Note(480, 98), new Note(480, 99),
            new Note(960, 100, 480), new Note(1920, 96), new Note(2040, 97),
            new Note(0, 116, 960),
        });

    [Fact]
    public void Good_Song_notes_mid_matches_its_definition()
    {
        var expected = GoodSongMidi();
        if (Environment.GetEnvironmentVariable("ROADIE_WRITE_FIXTURES") == "1")
        {
            var repo = AppContext.BaseDirectory;
            while (!System.IO.File.Exists(Path.Combine(repo, "global.json")))
            {
                repo = Path.GetDirectoryName(repo) ?? throw new InvalidOperationException("repo root not found");
            }

            System.IO.File.WriteAllBytes(Path.Combine(repo, "tests", "fixtures", "Songs", "Good Song", "notes.mid"), expected);
        }

        Assert.Equal(expected, System.IO.File.ReadAllBytes(Fixtures.Path("Good Song", "notes.mid")));
    }
}
