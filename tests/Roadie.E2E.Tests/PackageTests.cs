using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Roadie.E2E.Support;

namespace Roadie.E2E;

/// <summary>Starts Roadie the way the mod does (data in &lt;game&gt;\UserData\Roadie) against
/// a game folder some script or installer produced.</summary>
internal static class Boot
{
    public static RoadieApp Game(string gameDir, ListLog? log = null)
    {
        var app = new RoadieApp(RealFileSystem.Instance, log ?? new ListLog(), Path.Combine(gameDir, "UserData", "Roadie"));
        app.EnsureSongsDir();
        app.EnsureSettingsFile();
        app.Rescan();
        return app;
    }

    public static void AddGoodSong(string gameDir, string name = "Good Song")
    {
        var dest = Path.Combine(gameDir, "UserData", "Roadie", "Songs", name);
        Directory.CreateDirectory(dest);
        foreach (var f in Directory.GetFiles(Repo.Fixture("Good Song")))
        {
            File.Copy(f, Path.Combine(dest, Path.GetFileName(f)));
        }
    }

    public static void FindsASong(string gameDir)
    {
        AddGoodSong(gameDir);
        var log = new ListLog();
        var app = Game(gameDir, log);
        Assert.Equal("Good Song", Assert.Single(app.Songs).Id);
        Assert.Empty(app.Problems);
        Assert.True(File.Exists(app.SettingsPath));
    }
}

internal sealed class ListLog : ILog
{
    public List<string> Lines { get; } = new();

    public void Info(string message) => Lines.Add("[INFO] " + message);

    public void Warn(string message) => Lines.Add("[WARN] " + message);

    public void Error(string message) => Lines.Add("[ERROR] " + message);

    public void Debug(string message) => Lines.Add("[DEBUG] " + message);
}

public class PackageTests(ReleaseFixture release)
{
    private static string[] Entries(string zip)
    {
        using var archive = ZipFile.OpenRead(zip);
        return archive.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public void Mod_only_zip_has_exactly_the_Roadie_files()
    {
        Assert.Equal(ReleaseFixture.RoadieFiles, Entries(release.ModOnlyZip));
    }

    [Fact]
    public void Full_zip_has_MelonLoader_plus_the_Roadie_files_and_nothing_else()
    {
        var expected = FakeMelonLoader.Files.Keys.Concat(ReleaseFixture.RoadieFiles).Order(StringComparer.Ordinal);
        Assert.Equal(expected, Entries(release.FullZip));
    }

    [Fact]
    public void Full_zip_ships_MelonLoader_byte_for_byte_including_its_license()
    {
        foreach (var (name, text) in FakeMelonLoader.Files)
        {
            Assert.Equal(text, File.ReadAllText(Path.Combine(release.FullDir, name)));
        }
    }

    [Fact]
    public void Both_zips_hold_the_same_Roadie_files()
    {
        foreach (var name in ReleaseFixture.RoadieFiles)
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(release.ModOnlyDir, name)), File.ReadAllBytes(Path.Combine(release.FullDir, name)));
        }
    }

    [Fact]
    public void Entry_names_use_forward_slashes()
    {
        Assert.All(Entries(release.FullZip).Concat(Entries(release.ModOnlyZip)), e => Assert.DoesNotContain('\\', e));
    }

    [Fact]
    public void Roadie_dll_has_the_version_stamped_in()
    {
        Assert.StartsWith(ReleaseFixture.Version, FileVersionInfo.GetVersionInfo(release.ModDll).ProductVersion, StringComparison.Ordinal);
        Assert.Contains(ReleaseFixture.Version, Strings(release.ModDll));
    }

    [Fact]
    public void Roadie_dll_is_one_file_built_against_MelonLoader()
    {
        using var pe = new PEReader(File.OpenRead(release.ModDll));
        var md = pe.GetMetadataReader();
        var refs = md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name)).ToList();
        Assert.Contains("MelonLoader", refs);
        Assert.DoesNotContain("Roadie.Core", refs);
        Assert.Equal("Roadie", md.GetString(md.GetAssemblyDefinition().Name));
        var types = md.TypeDefinitions.Select(h => md.GetTypeDefinition(h)).Select(t => md.GetString(t.Namespace) + "." + md.GetString(t.Name)).ToList();
        Assert.Contains("Roadie.RoadieMod", types);
        Assert.Contains("Roadie.RoadieApp", types);
    }

    [Fact]
    public void Mod_only_zip_boots_and_finds_a_song()
    {
        using var game = new TempDir();
        CopyTree(release.ModOnlyDir, game.Path);
        Boot.FindsASong(game.Path);
    }

    [Fact]
    public void Full_zip_boots_and_finds_a_song()
    {
        using var game = new TempDir();
        CopyTree(release.FullDir, game.Path);
        Boot.FindsASong(game.Path);
    }

    [Fact]
    public void Songs_readme_is_not_mistaken_for_a_song()
    {
        using var game = new TempDir();
        CopyTree(release.ModOnlyDir, game.Path);
        var app = Boot.Game(game.Path);
        Assert.Empty(app.Songs);
        Assert.Empty(app.Problems);
    }

    [Fact]
    public void Leaves_no_build_or_stage_folders_behind()
    {
        Assert.Equal(
            new[] { $"Roadie-{ReleaseFixture.Version}-mod-only.zip", $"Roadie-{ReleaseFixture.Version}.zip" }.Order(StringComparer.Ordinal),
            Directory.EnumerateFileSystemEntries(release.Dist).Select(Path.GetFileName).Order(StringComparer.Ordinal)!);
    }

    internal static void CopyTree(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest);
        }
    }

    private static string Strings(string dll)
    {
        using var pe = new PEReader(File.OpenRead(dll));
        var md = pe.GetMetadataReader();
        var all = new List<string>();
        for (var h = MetadataTokens.UserStringHandle(1); !h.IsNil; h = md.GetNextHandle(h))
        {
            all.Add(md.GetUserString(h));
        }

        return string.Join("\n", all);
    }
}

public class PackageRefusalTests
{
    [Fact]
    public void Fails_on_a_checksum_mismatch_and_builds_nothing()
    {
        using var dir = new TempDir();
        var (zip, _) = FakeMelonLoader.Create(dir["ml"]);
        Run.Script("package.ps1", "-OutDir", dir["dist"], "-MelonLoaderZip", zip, "-MelonLoaderSha256", new string('0', 64), "-ModDll", Repo.Script("package.ps1"))
            .ShouldFail("checksum mismatch");
        Assert.Empty(Directory.EnumerateFiles(dir["dist"], "*.zip"));
    }

    [Fact]
    public void Fails_when_a_local_zip_is_used_without_its_checksum()
    {
        using var dir = new TempDir();
        var (zip, _) = FakeMelonLoader.Create(dir["ml"]);
        Run.Script("package.ps1", "-OutDir", dir["dist"], "-MelonLoaderZip", zip, "-ModDll", Repo.Script("package.ps1"))
            .ShouldFail("checksum mismatch");
    }

    [Fact]
    public void Fails_when_the_MelonLoader_zip_has_the_wrong_layout()
    {
        using var dir = new TempDir();
        var (zip, sha) = FakeMelonLoader.Create(dir["ml"], new Dictionary<string, string> { ["MelonLoader/net6/MelonLoader.dll"] = "x" });
        Run.Script("package.ps1", "-OutDir", dir["dist"], "-MelonLoaderZip", zip, "-MelonLoaderSha256", sha, "-ModDll", Repo.Script("package.ps1"))
            .ShouldFail("missing version.dll");
    }

    [Fact]
    public void Downloads_the_pinned_MelonLoader_and_verifies_it()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ROADIE_NETWORK_TESTS") == "1", "set ROADIE_NETWORK_TESTS=1 to download the real MelonLoader");
        using var dir = new TempDir();
        Run.Script("package.ps1", "-Version", "0.0.1-net", "-OutDir", dir.Path, "-ModDll", Repo.Script("package.ps1")).ShouldSucceed();
        using var archive = ZipFile.OpenRead(dir["Roadie-0.0.1-net.zip"]);
        Assert.Contains(archive.Entries, e => e.FullName == "MelonLoader/net6/MelonLoader.dll");
    }
}
