using System.Runtime.InteropServices;

namespace Roadie.Ui;

/// <summary>The standard Windows "Select Folder" window. It runs on its own thread so the
/// game keeps drawing while it's open; the game window is its owner, so the game doesn't
/// take input until it closes.</summary>
internal sealed class FolderPicker
{
    private const uint FosPickFolders = 0x20;
    private const uint FosForceFileSystem = 0x40;
    private const uint FosPathMustExist = 0x800;
    private const uint SigdnFileSysPath = 0x80058000;
    private const int ErrorCancelled = unchecked((int)0x800704C7);

    private readonly ILog _log;
    private volatile bool _done;
    private string? _path;

    public FolderPicker(ILog log) => _log = log;

    public bool Running { get; private set; }

    /// <summary>Opens the picker, starting in <paramref name="startPath"/> when it exists.</summary>
    public void Start(string title, string? startPath, IntPtr owner)
    {
        Running = true;
        _done = false;
        _path = null;
        var thread = new Thread(() =>
        {
            try
            {
                _path = Show(title, startPath, owner);
            }
            catch (Exception e)
            {
                _log.Warn("The folder picker failed: " + e.Message);
            }
            finally
            {
                _done = true;
            }
        })
        {
            IsBackground = true,
            Name = "Roadie folder picker",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>True once the picker has closed; <paramref name="path"/> is the folder
    /// picked, or null if the player cancelled.</summary>
    public bool TryFinish(out string? path)
    {
        path = null;
        if (!Running || !_done)
        {
            return false;
        }

        Running = false;
        path = _path;
        return true;
    }

    private static string? Show(string title, string? startPath, IntPtr owner)
    {
        var dialog = (IFileOpenDialog)new FileOpenDialog();
        try
        {
            dialog.GetOptions(out var options);
            dialog.SetOptions(options | FosPickFolders | FosForceFileSystem | FosPathMustExist);
            dialog.SetTitle(title);
            if (!string.IsNullOrEmpty(startPath) && Directory.Exists(startPath)
                && SHCreateItemFromParsingName(startPath, IntPtr.Zero, typeof(IShellItem).GUID, out var folder) == 0)
            {
                dialog.SetFolder(folder);
                Marshal.ReleaseComObject(folder);
            }

            var hr = dialog.Show(owner);
            if (hr == ErrorCancelled)
            {
                return null;
            }

            Marshal.ThrowExceptionForHR(hr);
            dialog.GetResult(out var item);
            try
            {
                item.GetDisplayName(SigdnFileSysPath, out var path);
                return path;
            }
            finally
            {
                Marshal.ReleaseComObject(item);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(dialog);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr bindContext, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

    [ComImport]
    [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
    private class FileOpenDialog
    {
    }

    // Only the methods up to GetResult are declared: COM calls go by position in the
    // interface, and nothing after GetResult is used.
    [ComImport]
    [Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog
    {
        [PreserveSig]
        int Show(IntPtr parent);

        void SetFileTypes(uint count, IntPtr filterSpec);

        void SetFileTypeIndex(uint index);

        void GetFileTypeIndex(out uint index);

        void Advise(IntPtr events, out uint cookie);

        void Unadvise(uint cookie);

        void SetOptions(uint options);

        void GetOptions(out uint options);

        void SetDefaultFolder(IShellItem folder);

        void SetFolder(IShellItem folder);

        void GetFolder(out IShellItem folder);

        void GetCurrentSelection(out IShellItem item);

        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);

        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);

        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);

        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);

        void GetResult(out IShellItem item);
    }

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid riid, out IntPtr result);

        void GetParent(out IShellItem parent);

        void GetDisplayName(uint type, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }
}
