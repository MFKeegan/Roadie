using System.Text;

namespace Roadie.Tests.Support;

/// <summary>An in-memory file system with Windows-style paths, so tests run the same on
/// every OS. Paths compare case-insensitively, like on Windows.</summary>
public sealed class MemoryFileSystem : IFileSystem
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _dirs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Paths that throw when read or listed, to test error handling.</summary>
    public Dictionary<string, Exception> Failures { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int Reads => _reads;

    private int _reads;

    public MemoryFileSystem AddFile(string path, string text = "") => AddFile(path, Encoding.UTF8.GetBytes(text));

    public MemoryFileSystem AddFile(string path, byte[] data)
    {
        path = Clean(path);
        _files[path] = data;
        AddDir(Parent(path)!);
        return this;
    }

    public MemoryFileSystem AddDir(string path)
    {
        for (var p = Clean(path); p != null; p = Parent(p))
        {
            _dirs.Add(p);
        }

        return this;
    }

    public void Delete(string path)
    {
        path = Clean(path);
        _files.Remove(path);
        foreach (var f in _files.Keys.Where(k => k.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            _files.Remove(f);
        }

        _dirs.RemoveWhere(d => d.Equals(path, StringComparison.OrdinalIgnoreCase) || d.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase));
    }

    public string Text(string path) => Encoding.UTF8.GetString(_files[Clean(path)]);

    public bool FileExists(string path) => _files.ContainsKey(Clean(path));

    public bool DirectoryExists(string path) => _dirs.Contains(Clean(path));

    public IEnumerable<string> GetDirectories(string path)
    {
        path = Clean(path);
        Fail(path);
        if (!_dirs.Contains(path))
        {
            throw new DirectoryNotFoundException("Could not find a part of the path '" + path + "'.");
        }

        return _dirs.Where(d => Parent(d)?.Equals(path, StringComparison.OrdinalIgnoreCase) == true).OrderBy(d => d, StringComparer.Ordinal).ToList();
    }

    public IEnumerable<string> GetFiles(string path)
    {
        path = Clean(path);
        Fail(path);
        return _files.Keys.Where(f => Parent(f)!.Equals(path, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).ToList();
    }

    public byte[] ReadAllBytes(string path)
    {
        path = Clean(path);
        Interlocked.Increment(ref _reads); // charts are read on several threads
        Fail(path);
        return _files.TryGetValue(path, out var data) ? data : throw new FileNotFoundException("Could not find file '" + path + "'.", path);
    }

    public string Stamp(string path)
    {
        path = Clean(path);
        Fail(path);
        return _files.TryGetValue(path, out var data)
            ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data))
            : throw new FileNotFoundException("Could not find file '" + path + "'.", path);
    }

    public void WriteAllBytesAtomic(string path, byte[] data)
    {
        path = Clean(path);
        Fail(path);
        if (!DirectoryExists(Parent(path)!))
        {
            throw new DirectoryNotFoundException("Could not find a part of the path '" + path + "'.");
        }

        _files[path] = data;
    }

    public void CreateDirectory(string path)
    {
        Fail(Clean(path));
        AddDir(path);
    }

    public string Combine(string directory, string name) => Clean(directory).TrimEnd('\\') + "\\" + name;

    public string GetFileName(string path)
    {
        path = Clean(path);
        var i = path.LastIndexOf('\\');
        return i < 0 ? path : path[(i + 1)..];
    }

    private void Fail(string path)
    {
        if (Failures.TryGetValue(path, out var e))
        {
            throw e;
        }
    }

    private static string Clean(string path) => path.Replace('/', '\\').TrimEnd('\\') is { Length: > 0 } p ? (p.EndsWith(':') ? p + "\\" : p) : path;

    private static string? Parent(string path)
    {
        var i = path.TrimEnd('\\').LastIndexOf('\\');
        if (i < 0)
        {
            return null;
        }

        var parent = path[..i];
        return parent.EndsWith(':') ? parent + "\\" : parent;
    }
}
