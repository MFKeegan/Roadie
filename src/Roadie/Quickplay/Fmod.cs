using System.Runtime.InteropServices;
using System.Text;

namespace Roadie.Quickplay;

/// <summary>The parts of FMOD, the game's audio engine, that Roadie calls directly. The game
/// has already loaded the library.</summary>
internal static class Fmod
{
    public const int Ok = 0;

    public const uint CreateStream = 0x80;
    public const uint CreateSample = 0x100;
    public const uint AccurateTime = 0x4000;

    /// <summary>Units for lengths.</summary>
    public const uint Milliseconds = 1;
    public const uint Bytes = 4;

    public const int Pcm16 = 2;

    public const uint EventDestroyed = 0x2;
    public const uint CreateProgrammerSound = 0x80;
    public const uint DestroyProgrammerSound = 0x100;

    public const int Playing = 0;
    public const int StopImmediately = 1;

    private const string Library = "fmodstudio";

    /// <exception cref="InvalidOperationException">FMOD reported an error.</exception>
    public static void Check(int result, string doing)
    {
        if (result != Ok)
        {
            throw new InvalidOperationException("FMOD error " + result + " " + doing);
        }
    }

    /// <summary>FMOD takes file names as UTF-8.</summary>
    public static byte[] FileName(string path) => Encoding.UTF8.GetBytes(path + "\0");

    [DllImport(Library, EntryPoint = "FMOD5_System_CreateSound")]
    public static extern int CreateSound(IntPtr system, byte[]? name, uint mode, IntPtr info, out IntPtr sound);

    [DllImport(Library, EntryPoint = "FMOD5_Sound_Release")]
    public static extern int ReleaseSound(IntPtr sound);

    [DllImport(Library, EntryPoint = "FMOD5_Sound_GetLength")]
    public static extern int GetLength(IntPtr sound, out uint length, uint unit);

    [DllImport(Library, EntryPoint = "FMOD5_Sound_GetFormat")]
    public static extern int GetFormat(IntPtr sound, out int type, out int format, out int channels, out int bits);

    [DllImport(Library, EntryPoint = "FMOD5_Sound_GetDefaults")]
    public static extern int GetDefaults(IntPtr sound, out float frequency, out int priority);

    [DllImport(Library, EntryPoint = "FMOD5_Sound_Lock")]
    public static extern int Lock(IntPtr sound, uint offset, uint length, out IntPtr data, out IntPtr data2, out uint size, out uint size2);

    [DllImport(Library, EntryPoint = "FMOD5_Sound_Unlock")]
    public static extern int Unlock(IntPtr sound, IntPtr data, IntPtr data2, uint size, uint size2);

    [DllImport(Library, EntryPoint = "FMOD_Studio_System_GetCoreSystem")]
    public static extern int GetCoreSystem(IntPtr studio, out IntPtr core);

    [DllImport(Library, EntryPoint = "FMOD_Studio_System_FlushCommands")]
    public static extern int FlushCommands(IntPtr studio);

    [DllImport(Library, EntryPoint = "FMOD_Studio_EventInstance_SetUserData")]
    public static extern int SetUserData(IntPtr instance, IntPtr data);

    [DllImport(Library, EntryPoint = "FMOD_Studio_EventInstance_GetUserData")]
    public static extern int GetUserData(IntPtr instance, out IntPtr data);

    [DllImport(Library, EntryPoint = "FMOD_Studio_EventInstance_SetCallback")]
    public static extern unsafe int SetCallback(IntPtr instance, delegate* unmanaged[Stdcall]<uint, IntPtr, IntPtr, int> callback, uint mask);

    [DllImport(Library, EntryPoint = "FMOD_Studio_EventInstance_SetPaused")]
    public static extern int SetPaused(IntPtr instance, int paused);

    [DllImport(Library, EntryPoint = "FMOD_Studio_EventInstance_Start")]
    public static extern int Start(IntPtr instance);

    [DllImport(Library, EntryPoint = "FMOD_Studio_EventInstance_Stop")]
    public static extern int Stop(IntPtr instance, int mode);

    [DllImport(Library, EntryPoint = "FMOD_Studio_EventInstance_Release")]
    public static extern int Release(IntPtr instance);

    [DllImport(Library, EntryPoint = "FMOD_Studio_EventInstance_GetPlaybackState")]
    public static extern int GetPlaybackState(IntPtr instance, out int state);

    /// <summary>FMOD_STUDIO_PROGRAMMER_SOUND_PROPERTIES.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProgrammerSound
    {
        public IntPtr Name;
        public IntPtr Sound;
        public int SubsoundIndex;
    }
}
