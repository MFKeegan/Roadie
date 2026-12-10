using System.Xml.Linq;
using Roadie.E2E.Support;

namespace Roadie.E2E;

/// <summary>scripts/dev-install.ps1 against fake game folders. Windows only, like the
/// script (it reads Steam from the registry and is meant for Windows game installs).</summary>
public sealed class DevInstallTests : IDisposable
{
    private readonly ReleaseFixture _release;
    private readonly TempDir _dir = new("roadie-dev");

    public DevInstallTests(ReleaseFixture release)
    {
        _release = release;
        Assert.SkipUnless(Run.IsWindows, "dev-install.ps1 is Windows only");
    }

    public void Dispose() => _dir.Dispose();

    private string Game => _dir["STAGE TOUR"];

    private string Props => _dir["local.props"];

    /// <summary>Runs the script kept away from this machine's real Steam, Epic and repo
    /// local.props; <paramref name="args"/> can override any of that.</summary>
    private RunResult DevInstall(params string[] args)
    {
        var defaults = new Dictionary<string, string>
        {
            ["-SteamPath"] = _dir["no-steam"],
            ["-EpicManifests"] = _dir["no-epic"],
            ["-MelonLoaderZip"] = _release.MelonLoaderZip,
            ["-MelonLoaderSha256"] = _release.MelonLoaderSha256,
            ["-LocalProps"] = Props,
        };
        var all = new List<string>(args);
        foreach (var (name, value) in defaults)
        {
            if (!args.Contains(name))
            {
                all.Add(name);
                all.Add(value);
            }
        }

        all.Add("-NoBuild");
        return Run.Script("dev-install.ps1", all.ToArray());
    }

    private string GameDirInProps() =>
        XDocument.Load(Props).Descendants("RoadieGameDir").Single().Value;

    private bool Has(string relative) => File.Exists(Path.Combine(Game, relative));

    [Fact]
    public void Installs_MelonLoader_writes_local_props_and_makes_the_Songs_folder()
    {
        FakeGame.Create(Game);
        var r = DevInstall("-GameDir", Game).ShouldSucceed();
        Assert.Contains("Installed MelonLoader", r.Output, StringComparison.Ordinal);
        Assert.All(FakeMelonLoader.Files.Keys, f => Assert.True(Has(f), f + " missing"));
        Assert.True(Directory.Exists(Path.Combine(Game, "UserData", "Roadie", "Songs")));
        Assert.True(Directory.Exists(Path.Combine(Game, "Mods")));
        Assert.Equal(Game, GameDirInProps());
    }

    [Fact]
    public void Writes_a_path_with_xml_special_characters_safely()
    {
        var game = FakeGame.Create(_dir["Rock & Roll's Games"]);
        DevInstall("-GameDir", game).ShouldSucceed();
        Assert.Equal(game, GameDirInProps());
    }

    [Fact]
    public void Can_run_again_and_keeps_an_existing_MelonLoader()
    {
        FakeGame.Create(Game);
        DevInstall("-GameDir", Game).ShouldSucceed();
        File.WriteAllText(Path.Combine(Game, "version.dll"), "updated by the player");
        var r = DevInstall("-GameDir", Game).ShouldSucceed();
        Assert.Contains("already installed", r.Output, StringComparison.Ordinal);
        Assert.Equal("updated by the player", File.ReadAllText(Path.Combine(Game, "version.dll")));
    }

    [Fact]
    public void Finds_a_Steam_install_in_a_secondary_library()
    {
        var steam = _dir["Steam"];
        var lib = _dir["Library 2"];
        _ = _dir.Write("Steam/steamapps/libraryfolders.vdf", FakeGame.LibraryFolders(steam, lib));
        _ = _dir.Write("Library 2/steamapps/appmanifest_4452700.acf", FakeGame.SteamManifest("STAGE TOUR"));
        var game = FakeGame.Create(Path.Combine(lib, "steamapps", "common", "STAGE TOUR"));
        DevInstall("-SteamPath", steam).ShouldSucceed();
        Assert.Equal(game, GameDirInProps());
    }

    [Fact]
    public void Finds_an_Epic_install()
    {
        var game = FakeGame.Create(_dir["Epic Games", "StageTour"]);
        _ = _dir.Write("Manifests/A.item", FakeGame.EpicItem("STAGE TOUR", game));
        DevInstall("-EpicManifests", _dir["Manifests"]).ShouldSucceed();
        Assert.Equal(game, GameDirInProps());
    }

    [Fact]
    public void Fails_clearly_when_the_game_isnt_installed()
    {
        DevInstall().ShouldFail("Stage Tour wasn't found");
        Assert.False(File.Exists(Props));
    }

    [Fact]
    public void Fails_clearly_when_GameDir_isnt_the_game()
    {
        Directory.CreateDirectory(Game);
        DevInstall("-GameDir", Game).ShouldFail("No StageTour.exe");
    }

    [Fact]
    public void Refuses_to_replace_another_tools_version_dll()
    {
        FakeGame.Create(Game);
        File.WriteAllText(Path.Combine(Game, "version.dll"), "other tool");
        DevInstall("-GameDir", Game).ShouldFail("belongs to another tool");
        Assert.Equal("other tool", File.ReadAllText(Path.Combine(Game, "version.dll")));
        Assert.False(File.Exists(Props));
        Assert.False(Directory.Exists(Path.Combine(Game, "MelonLoader")));
    }

    [Fact]
    public void Remove_deletes_only_Roadie_dll_and_local_props()
    {
        FakeGame.Create(Game);
        DevInstall("-GameDir", Game).ShouldSucceed();
        File.WriteAllText(Path.Combine(Game, "Mods", "Roadie.dll"), "dev build");
        File.WriteAllText(Path.Combine(Game, "Mods", "Other.dll"), "someone else's mod");
        File.WriteAllText(Path.Combine(Game, "UserData", "Roadie", "settings.ini"), "[general]\n");

        DevInstall("-GameDir", Game, "-Remove").ShouldSucceed();
        Assert.False(Has(@"Mods\Roadie.dll"));
        Assert.False(File.Exists(Props));
        Assert.True(Has(@"Mods\Other.dll"));
        Assert.True(Has("version.dll"));
        Assert.True(Has(@"UserData\Roadie\settings.ini"));
    }

    [Fact]
    public void Remove_is_fine_with_nothing_to_remove()
    {
        FakeGame.Create(Game);
        var r = DevInstall("-GameDir", Game, "-Remove").ShouldSucceed();
        Assert.Contains("No Mods\\Roadie.dll to remove", r.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_build_with_the_game_folder_set_copies_Roadie_dll_into_Mods()
    {
        FakeGame.Create(Game);
        Directory.CreateDirectory(Path.Combine(Game, "Mods"));
        Run.Process("dotnet", new[]
        {
            "build", Repo.Path("src", "Roadie", "Roadie.csproj"), "--nologo", "-v", "quiet",
            "-p:RoadieGameDir=" + Game, "-o", _dir["build"],
        }, TimeSpan.FromMinutes(5)).ShouldSucceed();
        Assert.True(Has(@"Mods\Roadie.dll"));
    }
}
