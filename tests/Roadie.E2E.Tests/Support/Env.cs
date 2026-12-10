using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Roadie.E2E.Support;

internal static class Repo
{
    public static readonly string Root = FindRoot();

    public static string Path(params string[] parts) => System.IO.Path.Combine(new[] { Root }.Concat(parts).ToArray());

    public static string Script(string name) => Path("scripts", name);

    public static string Fixture(params string[] parts) =>
        System.IO.Path.Combine(new[] { AppContext.BaseDirectory, "fixtures", "Songs" }.Concat(parts).ToArray());

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "global.json")) && Directory.Exists(System.IO.Path.Combine(dir.FullName, "scripts")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Can't find the repo root above " + AppContext.BaseDirectory);
    }
}

internal sealed record RunResult(int ExitCode, string Output)
{
    public RunResult ShouldSucceed()
    {
        Assert.True(ExitCode == 0, $"exit code {ExitCode}:\n{Output}");
        return this;
    }

    public RunResult ShouldFail(string expected)
    {
        Assert.True(ExitCode != 0, "expected a failure:\n" + Output);
        Assert.Contains(expected, Output, StringComparison.Ordinal);
        return this;
    }
}

internal static class Run
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    /// <summary>Windows PowerShell 5.1 on Windows (what players and most contributors have),
    /// PowerShell 7 elsewhere.</summary>
    public static string PowerShell => IsWindows ? "powershell.exe" : "pwsh";

    public static RunResult Script(string script, params string[] args) =>
        Process(PowerShell, new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Repo.Script(script) }.Concat(args), TimeSpan.FromMinutes(5));

    public static RunResult Process(string exe, IEnumerable<string> args, TimeSpan timeout)
    {
        var info = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = Repo.Root,
        };
        foreach (var a in args)
        {
            info.ArgumentList.Add(a);
        }

        using var p = System.Diagnostics.Process.Start(info)!;
        var output = new StringBuilder();
        p.OutputDataReceived += (_, e) => { lock (output) { output.AppendLine(e.Data); } };
        p.ErrorDataReceived += (_, e) => { lock (output) { output.AppendLine(e.Data); } };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (!p.WaitForExit(timeout))
        {
            p.Kill(entireProcessTree: true);
            throw new TimeoutException($"{exe} timed out after {timeout}:\n{output}");
        }

        p.WaitForExit();
        lock (output)
        {
            return new RunResult(p.ExitCode, output.ToString());
        }
    }
}

/// <summary>A temp folder deleted afterwards.</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir(string name = "roadie-e2e")
    {
        // Long path form: 8.3 short names in TEMP confuse path comparisons in the scripts.
        var temp = new DirectoryInfo(System.IO.Path.GetTempPath()).FullName;
        Path = System.IO.Path.Combine(temp, name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string this[params string[] parts] => System.IO.Path.Combine(new[] { Path }.Concat(parts).ToArray());

    public string Write(string relative, string text = "")
    {
        var full = this[relative.Split('/', '\\')];
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    public void Dispose()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }

                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(500);
            }
        }
    }
}

/// <summary>A small zip shaped like a MelonLoader release, so tests never download it.</summary>
internal static class FakeMelonLoader
{
    public static readonly Dictionary<string, string> Files = new()
    {
        ["version.dll"] = "fake MelonLoader proxy",
        ["MelonLoader/net6/MelonLoader.dll"] = "fake MelonLoader core",
        ["MelonLoader/net6/0Harmony.dll"] = "fake Harmony",
        ["MelonLoader/Documentation/LICENSE.md"] = "fake MelonLoader license",
    };

    public static (string Zip, string Sha256) Create(string dir, IDictionary<string, string>? files = null)
    {
        Directory.CreateDirectory(dir);
        var zip = Path.Combine(dir, "MelonLoader.x64.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (var (name, text) in files ?? Files)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return (zip, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(zip))));
    }
}

/// <summary>A folder that looks like a Stage Tour install to the scripts and installer.</summary>
internal static class FakeGame
{
    public static string Create(string dir)
    {
        Directory.CreateDirectory(Path.Combine(dir, "StageTour_Data"));
        File.WriteAllText(Path.Combine(dir, "StageTour.exe"), "");
        File.WriteAllText(Path.Combine(dir, "UnityPlayer.dll"), "");
        return dir;
    }

    public static string SteamManifest(string installDir) =>
        "\"AppState\"\n{\n\t\"appid\"\t\t\"4452700\"\n\t\"installdir\"\t\t\"" + installDir + "\"\n}\n";

    public static string LibraryFolders(params string[] paths) =>
        "\"libraryfolders\"\n{\n" + string.Concat(paths.Select((p, i) =>
            $"\t\"{i}\"\n\t{{\n\t\t\"path\"\t\t\"{p.Replace("\\", "\\\\", StringComparison.Ordinal)}\"\n\t}}\n")) + "}\n";

    public static string EpicItem(string displayName, string location) =>
        "{\n\t\"FormatVersion\": 0,\n\t\"DisplayName\": \"" + displayName + "\",\n\t\"InstallLocation\": \""
        + location.Replace("\\", "\\\\", StringComparison.Ordinal) + "\",\n\t\"AppName\": \"x\"\n}\n";
}
