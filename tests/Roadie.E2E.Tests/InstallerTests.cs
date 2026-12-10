using Roadie.E2E.Support;

namespace Roadie.E2E;

/// <summary>Builds a test installer (fake MelonLoader, its own AppId, no Add/Remove
/// Programs entry) once, then runs silent installs into fake game folders.</summary>
public sealed class InstallerFixture : IDisposable
{
    private readonly TempDir _dir = new("roadie-installer");

    public InstallerFixture()
    {
        Available = Run.IsWindows && FindIscc() != null;
        if (!Available)
        {
            return;
        }

        var (zip, sha) = FakeMelonLoader.Create(_dir["fake-ml"]);
        var dll = (ReleaseFixture.Current ?? throw new InvalidOperationException("release fixture not created")).ModDll;
        Run.Script("build-installer.ps1", "-Version", ReleaseFixture.Version, "-OutDir", _dir["dist"],
            "-MelonLoaderZip", zip, "-MelonLoaderSha256", sha, "-ModDll", dll, "-TestBuild").ShouldSucceed();
        Setup = _dir["dist", $"Roadie-Setup-{ReleaseFixture.Version}.exe"];
        Assert.True(File.Exists(Setup), "installer not created");
        Empty = _dir["empty"];
        Directory.CreateDirectory(Empty);
        Missing = _dir["does-not-exist"];
    }

    public bool Available { get; }

    public string Setup { get; } = "";

    /// <summary>An empty folder and a missing one, to keep game detection away from this
    /// machine's real Steam and Epic installs.</summary>
    public string Empty { get; } = "";

    public string Missing { get; } = "";

    public string Root => _dir.Path;

    public void Dispose() => _dir.Dispose();

    private static string? FindIscc()
    {
        string?[] candidates =
        {
            Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", "Programs", "Inno Setup 6", "ISCC.exe"),
            Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? "", "Inno Setup 6", "ISCC.exe"),
            Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles") ?? "", "Inno Setup 6", "ISCC.exe"),
        };
        return candidates.FirstOrDefault(File.Exists);
    }
}

public sealed class InstallerTests : IClassFixture<InstallerFixture>, IDisposable
{
    private static readonly string[] Silent = { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART" };

    private readonly InstallerFixture _fx;
    private readonly TempDir _dir = new("roadie-game");

    public InstallerTests(InstallerFixture fx, ReleaseFixture _)
    {
        _fx = fx;
        Assert.SkipUnless(fx.Available, "Windows with Inno Setup 6 needed (winget install JRSoftware.InnoSetup)");
    }

    public void Dispose() => _dir.Dispose();

    private string Game => _dir["STAGE TOUR"];

    private string NewGame() => FakeGame.Create(Game);

    private string[] Isolated(string? steam = null, string? epic = null) =>
        new[] { $"/STEAMPATH={steam ?? _fx.Missing}", $"/EPICMANIFESTS={epic ?? _fx.Empty}" };

    /// <summary>Runs Setup.exe (which waits for its own setup process) and returns its exit code.</summary>
    private RunResult Exec(string exe, params string[] args)
    {
        var log = _dir["inno-" + Guid.NewGuid().ToString("N")[..6] + ".log"];
        var result = Run.Process(exe, Silent.Concat(args).Append("/LOG=" + log), TimeSpan.FromMinutes(2));
        return result with { Output = result.Output + ReadShared(log) };
    }

    /// <summary>The uninstaller's second phase may still have its log open.</summary>
    private static string ReadShared(string path)
    {
        if (!File.Exists(path))
        {
            return "(no Inno log)";
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private RunResult Install(string dir, params string[] extra) => Exec(_fx.Setup, new[] { "/DIR=" + dir }.Concat(Isolated()).Concat(extra).ToArray());

    /// <summary>The uninstaller hands off to a copy of itself in TEMP and returns early,
    /// so wait for Roadie.dll to go.</summary>
    private void Uninstall(string dir)
    {
        var exe = Path.Combine(dir, "UserData", "Roadie", "uninstall", "unins000.exe");
        Assert.True(File.Exists(exe), "uninstaller missing");
        Exec(exe).ShouldSucceed();
        var dll = Path.Combine(dir, "Mods", "Roadie.dll");
        for (var i = 0; i < 40 && File.Exists(dll); i++)
        {
            Thread.Sleep(250);
        }

        Thread.Sleep(500);
    }

    private static bool Has(string dir, string relative) => File.Exists(Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar)));

    private static void RoadieInstalled(string dir) =>
        Assert.All(ReleaseFixture.RoadieFiles, f => Assert.True(Has(dir, f), f + " missing"));

    [Fact]
    public void Fresh_install_puts_MelonLoader_and_Roadie_in_the_game_folder()
    {
        NewGame();
        Install(Game).ShouldSucceed();
        RoadieInstalled(Game);
        Assert.All(FakeMelonLoader.Files.Keys, f => Assert.True(Has(Game, f), f + " missing"));
        Assert.False(Has(Game, "UserData/Roadie/settings.ini"), "settings.ini must come from the mod, not the installer");
    }

    [Fact]
    public void Fresh_install_boots_and_finds_a_song()
    {
        NewGame();
        Install(Game).ShouldSucceed();
        Boot.FindsASong(Game);
    }

    [Fact]
    public void Leaves_an_existing_MelonLoader_untouched_even_after_uninstalling()
    {
        NewGame();
        File.WriteAllText(Path.Combine(Game, "version.dll"), "player's MelonLoader");
        Directory.CreateDirectory(Path.Combine(Game, "MelonLoader", "net6"));
        File.WriteAllText(Path.Combine(Game, "MelonLoader", "net6", "MelonLoader.dll"), "player's core");

        Install(Game).ShouldSucceed();
        RoadieInstalled(Game);
        Assert.Equal("player's MelonLoader", File.ReadAllText(Path.Combine(Game, "version.dll")));
        Assert.False(Has(Game, "MelonLoader/Documentation/LICENSE.md"));

        Uninstall(Game);
        Assert.False(Has(Game, "Mods/Roadie.dll"));
        Assert.Equal("player's MelonLoader", File.ReadAllText(Path.Combine(Game, "version.dll")));
        Assert.True(Has(Game, "MelonLoader/net6/MelonLoader.dll"));
    }

    [Fact]
    public void Refuses_a_folder_without_StageTour_exe()
    {
        Directory.CreateDirectory(Game);
        Install(Game).ShouldFail("StageTour.exe");
        Assert.False(Has(Game, "Mods/Roadie.dll"));
    }

    [Fact]
    public void Refuses_to_replace_another_tools_version_dll()
    {
        NewGame();
        File.WriteAllText(Path.Combine(Game, "version.dll"), "some other proxy");
        Install(Game).ShouldFail("version.dll");
        Assert.Equal("some other proxy", File.ReadAllText(Path.Combine(Game, "version.dll")));
        Assert.False(Has(Game, "Mods/Roadie.dll"));
    }

    [Fact]
    public void Upgrade_keeps_settings_and_songs_and_restores_deleted_files()
    {
        NewGame();
        Install(Game).ShouldSucceed();
        Boot.AddGoodSong(Game);
        var settings = Path.Combine(Game, "UserData", "Roadie", "settings.ini");
        File.WriteAllText(settings, "[folders]\n1 = D:\\Mine\n");
        File.Delete(Path.Combine(Game, "UserData", "Roadie", "Songs", "README.txt"));

        Install(Game).ShouldSucceed();
        Assert.Equal("[folders]\n1 = D:\\Mine\n", File.ReadAllText(settings));
        Assert.True(Has(Game, "UserData/Roadie/Songs/Good Song/notes.mid"));
        RoadieInstalled(Game);
    }

    [Fact]
    public void Uninstall_removes_Roadie_and_its_MelonLoader_but_keeps_songs_and_settings()
    {
        NewGame();
        Install(Game).ShouldSucceed();
        Boot.FindsASong(Game);

        Uninstall(Game);
        Assert.False(Has(Game, "Mods/Roadie.dll"));
        Assert.False(Has(Game, "version.dll"));
        Assert.False(Has(Game, "MelonLoader/net6/MelonLoader.dll"));
        Assert.True(Has(Game, "UserData/Roadie/Songs/Good Song/song.ini"));
        Assert.True(Has(Game, "UserData/Roadie/settings.ini"));
        Assert.True(Has(Game, "StageTour.exe"));
    }

    [Fact]
    public void Finds_a_Steam_install_in_a_secondary_library()
    {
        var steam = _dir["Steam"];
        var lib = _dir["Library 2"];
        _ = _dir.Write("Steam/steamapps/libraryfolders.vdf", FakeGame.LibraryFolders(steam, lib));
        _ = _dir.Write("Library 2/steamapps/appmanifest_4452700.acf", FakeGame.SteamManifest("STAGE TOUR"));
        var game = FakeGame.Create(Path.Combine(lib, "steamapps", "common", "STAGE TOUR"));

        Exec(_fx.Setup, Isolated(steam: steam)).ShouldSucceed();
        RoadieInstalled(game);
        Uninstall(game);
    }

    [Fact]
    public void Finds_a_Steam_install_in_the_main_Steam_folder()
    {
        var steam = _dir["Steam"];
        _ = _dir.Write("Steam/steamapps/appmanifest_4452700.acf", FakeGame.SteamManifest("STAGE TOUR"));
        var game = FakeGame.Create(Path.Combine(steam, "steamapps", "common", "STAGE TOUR"));

        Exec(_fx.Setup, Isolated(steam: steam)).ShouldSucceed();
        RoadieInstalled(game);
        Uninstall(game);
    }

    [Fact]
    public void Finds_an_Epic_install()
    {
        var game = FakeGame.Create(_dir["Epic Games", "StageTour"]);
        _ = _dir.Write("Manifests/ABC123.item", FakeGame.EpicItem("STAGE TOUR", game));
        _ = _dir.Write("Manifests/Other.item", FakeGame.EpicItem("Some Other Game", @"C:\Nope"));

        Exec(_fx.Setup, Isolated(epic: _dir["Manifests"])).ShouldSucceed();
        RoadieInstalled(game);
        Uninstall(game);
    }

    [Fact]
    public void Fails_cleanly_in_silent_mode_when_the_game_cant_be_found()
    {
        Assert.NotEqual(0, Exec(_fx.Setup, Isolated()).ExitCode);
    }
}
