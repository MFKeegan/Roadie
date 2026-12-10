using System.Globalization;

namespace Roadie;

/// <summary>The file access Roadie needs. Tests use an in-memory version.</summary>
public interface IFileSystem
{
    bool DirectoryExists(string path);

    bool FileExists(string path);

    /// <summary>Full paths of the folders directly inside <paramref name="path"/>.</summary>
    IEnumerable<string> GetDirectories(string path);

    /// <summary>Full paths of the files directly inside <paramref name="path"/>.</summary>
    IEnumerable<string> GetFiles(string path);

    byte[] ReadAllBytes(string path);

    /// <summary>Changes when the file does (its size and time), without reading it.</summary>
    string Stamp(string path);

    /// <summary>Writes <c>path.tmp</c> first and then replaces <paramref name="path"/>,
    /// so a crash mid-write never leaves half a file.</summary>
    void WriteAllBytesAtomic(string path, byte[] data);

    void CreateDirectory(string path);

    string Combine(string directory, string name);

    string GetFileName(string path);
}

public sealed class RealFileSystem : IFileSystem
{
    public static readonly RealFileSystem Instance = new();

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool FileExists(string path) => File.Exists(path);

    public IEnumerable<string> GetDirectories(string path) => Directory.EnumerateDirectories(path);

    public IEnumerable<string> GetFiles(string path) => Directory.EnumerateFiles(path);

    public byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);

    public string Stamp(string path)
    {
        var file = new FileInfo(path);
        return file.Length.ToString(CultureInfo.InvariantCulture) + "-" + file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
    }

    public void WriteAllBytesAtomic(string path, byte[] data)
    {
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, path, overwrite: true);
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public string Combine(string directory, string name) => Path.Combine(directory, name);

    public string GetFileName(string path) => Path.GetFileName(path);
}
