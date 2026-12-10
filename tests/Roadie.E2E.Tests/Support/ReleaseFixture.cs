using System.IO.Compression;

[assembly: AssemblyFixture(typeof(Roadie.E2E.Support.ReleaseFixture))]

namespace Roadie.E2E.Support;

/// <summary>Builds the release zips once for the whole run, with a fake MelonLoader,
/// and extracts them so tests can look inside.</summary>
public sealed class ReleaseFixture : IDisposable
{
    public const string Version = "9.9.9-e2e";

    private readonly TempDir _dir = new("roadie-release");

    public ReleaseFixture()
    {
        (MelonLoaderZip, MelonLoaderSha256) = FakeMelonLoader.Create(_dir["fake-ml"]);
        Dist = _dir["dist"];
        Run.Script("package.ps1", "-Version", Version, "-OutDir", Dist, "-MelonLoaderZip", MelonLoaderZip, "-MelonLoaderSha256", MelonLoaderSha256)
            .ShouldSucceed();
        FullZip = Path.Combine(Dist, $"Roadie-{Version}.zip");
        ModOnlyZip = Path.Combine(Dist, $"Roadie-{Version}-mod-only.zip");
        FullDir = _dir["full"];
        ModOnlyDir = _dir["mod-only"];
        ZipFile.ExtractToDirectory(FullZip, FullDir);
        ZipFile.ExtractToDirectory(ModOnlyZip, ModOnlyDir);
        ModDll = Path.Combine(ModOnlyDir, "Mods", "Roadie.dll");
        Current = this;
    }

    /// <summary>The run's release, for class fixtures (created after it) that need it.</summary>
    public static ReleaseFixture? Current { get; private set; }

    public string MelonLoaderZip { get; }

    public string MelonLoaderSha256 { get; }

    public string Dist { get; }

    public string FullZip { get; }

    public string ModOnlyZip { get; }

    public string FullDir { get; }

    public string ModOnlyDir { get; }

    /// <summary>The built Roadie.dll, for scripts that take -ModDll.</summary>
    public string ModDll { get; }

    public static readonly string[] RoadieFiles =
    {
        "Mods/Roadie.dll",
        "UserData/Roadie/LICENSE.txt",
        "UserData/Roadie/Songs/README.txt",
    };

    public void Dispose() => _dir.Dispose();
}
