using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Roadie.Songs;
using UnityEngine;

namespace Roadie.Quickplay;

/// <summary>Loads a song's album.png or album.jpg. Only for the game's main thread.</summary>
internal static class AlbumArt
{
    private const int Kept = 12;

    private static readonly string[] Names = { "album.png", "album.jpg", "album.jpeg" };
    private static readonly List<(string Folder, Texture2D? Art)> Recent = new();

    // The game leaves out the C# side of Unity's image loader, but not the loader.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte LoadImage(IntPtr texture, ref Bytes data, byte markNonReadable);

    private static LoadImage? _loadImage;

    /// <returns>Null without album art, which the game shows its own placeholder for.</returns>
    public static Texture2D? Load(Song song, ILog log)
    {
        var i = Recent.FindIndex(r => r.Folder == song.Folder);
        if (i >= 0 && (Recent[i].Art == null || Recent[i].Art!))
        {
            return Recent[i].Art;
        }

        Texture2D? art = null;
        try
        {
            var path = Names.Select(n => Path.Combine(song.Folder, n)).FirstOrDefault(File.Exists);
            art = path == null ? null : Read(path);
        }
        catch (Exception e)
        {
            log.Debug("Couldn't load the album art in " + song.Folder + ": " + e.Message);
        }

        if (i >= 0)
        {
            Recent.RemoveAt(i);
        }

        Recent.Add((song.Folder, art));
        if (Recent.Count > Kept)
        {
            if (Recent[0].Art is { } old && old)
            {
                UnityEngine.Object.DestroyImmediate(old);
            }

            Recent.RemoveAt(0);
        }

        return art;
    }

    private static Texture2D? Read(string path)
    {
        _loadImage ??= IL2CPP.ResolveICall<LoadImage>("UnityEngine.ImageConversion::LoadImage_Injected");
        var texture = new Texture2D(2, 2) { hideFlags = HideFlags.HideAndDontSave };
        var bytes = File.ReadAllBytes(path);
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var data = new Bytes { Start = pin.AddrOfPinnedObject(), Length = bytes.Length };
            if (_loadImage(NativeObject(texture), ref data, 1) != 0)
            {
                return texture;
            }
        }
        finally
        {
            pin.Free();
        }

        UnityEngine.Object.DestroyImmediate(texture);
        return null;
    }

    /// <summary>Unity's own object behind a C# one.</summary>
    private static IntPtr NativeObject(Texture2D texture)
    {
        var type = IL2CPP.il2cpp_object_get_class(texture.Pointer);
        var field = IntPtr.Zero;
        while (type != IntPtr.Zero && field == IntPtr.Zero)
        {
            field = IL2CPP.il2cpp_class_get_field_from_name(type, "m_CachedPtr");
            type = IL2CPP.il2cpp_class_get_parent(type);
        }

        var native = field == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(texture.Pointer, (int)IL2CPP.il2cpp_field_get_offset(field));
        return native != IntPtr.Zero ? native : throw new InvalidOperationException("the texture has no native object");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bytes
    {
        public IntPtr Start;
        public int Length;
    }
}
