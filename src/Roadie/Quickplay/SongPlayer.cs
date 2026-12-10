using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roadie.Library;

namespace Roadie.Quickplay;

/// <summary>Plays a custom song's audio through the game's own song event, so its volume
/// settings, muting on missed notes, whammy and effects work as they do for any song. The event
/// asks for each stem's sound by name.</summary>
internal static unsafe class SongPlayer
{
    private const double StartTimeoutSeconds = 10;

    /// <returns>The game's SongAudio, paused at the start.</returns>
    public static object Start(string name, IReadOnlyDictionary<GameStem, IReadOnlyList<string>> stems, float speed, ILog log)
    {
        var time = Stopwatch.StartNew();
        var runtime = Game.Class(GameNames.FmodAssembly, GameNames.AudioRuntime);
        var studio = Handle(Game.GetStatic(runtime, "StudioSystem")!);
        Fmod.Check(Fmod.GetCoreSystem(studio, out var core), "finding its audio system");

        var find = Game.Method(runtime, "PathToEventReference", 1);
        var audioType = Game.Class(GameNames.CommonAssembly, GameNames.SongAudio);
        Game.SetStatic(audioType, "_stagePowerSnapshotEvent", Game.CallStatic(find, GameNames.StagePowerSnapshot));
        var songEvent = Game.CallStatic(find, GameNames.SongEvent)!;
        var create = Game.Method(runtime, "CreateInstance", 1, p => p[0].ParameterType.IsInstanceOfType(songEvent));

        var sounds = SongSounds.Open(core, stems, log);
        var handle = GCHandle.Alloc(sounds);
        object instance;
        IntPtr native;
        try
        {
            instance = Game.CallStatic(create, songEvent)!;
            native = Handle(instance);
            Fmod.Check(Fmod.SetUserData(native, GCHandle.ToIntPtr(handle)), "setting up the song");
            Fmod.Check(
                Fmod.SetCallback(native, &OnEvent, Fmod.EventDestroyed | Fmod.CreateProgrammerSound | Fmod.DestroyProgrammerSound),
                "setting up the song");
        }
        catch
        {
            handle.Free();
            sounds.Dispose();
            throw;
        }

        // From here on, the sounds are let go when the event ends.
        var length = sounds.LengthMs;
        var count = sounds.Count;
        _ = Fmod.SetPaused(native, 1);
        var started = Fmod.Start(native);
        _ = Fmod.Release(native); // once it stops
        _ = Fmod.FlushCommands(studio);
        Fmod.Check(started, "starting the song");
        WaitUntilPlaying(native, studio);

        log.Debug(string.Format(CultureInfo.InvariantCulture, "Loaded {0} stem(s) of {1} in {2} ms", count, name, time.ElapsedMilliseconds));
        return Activator.CreateInstance(audioType, instance, name, length, speed)!;
    }

    private static void WaitUntilPlaying(IntPtr instance, IntPtr studio)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var result = Fmod.GetPlaybackState(instance, out var state);
            if (result == Fmod.Ok && state == Fmod.Playing)
            {
                return;
            }

            if (result != Fmod.Ok || waited.Elapsed.TotalSeconds > StartTimeoutSeconds)
            {
                _ = Fmod.Stop(instance, Fmod.StopImmediately);
                _ = Fmod.FlushCommands(studio);
                throw new InvalidOperationException("the song didn't start playing");
            }

            Thread.Sleep(2);
        }
    }

    /// <summary>The game's FMOD structs hold nothing but FMOD's own handle.</summary>
    private static IntPtr Handle(object fmodStruct) => (IntPtr)fmodStruct.GetType().GetField("handle")!.GetValue(fmodStruct)!;

    /// <summary>Called by FMOD, on its own thread. Nothing may be thrown out of it.</summary>
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int OnEvent(uint type, IntPtr instance, IntPtr parameters)
    {
        try
        {
            if (Fmod.GetUserData(instance, out var data) != Fmod.Ok || data == IntPtr.Zero)
            {
                return Fmod.Ok;
            }

            var handle = GCHandle.FromIntPtr(data);
            if (handle.Target is not SongSounds sounds)
            {
                return Fmod.Ok;
            }

            if (type == Fmod.CreateProgrammerSound)
            {
                var wanted = (Fmod.ProgrammerSound*)parameters;
                var sound = sounds.Find(Marshal.PtrToStringUTF8(wanted->Name) ?? string.Empty);
                if (sound != IntPtr.Zero)
                {
                    wanted->Sound = sound;
                    wanted->SubsoundIndex = -1;
                }
            }
            else if (type == Fmod.EventDestroyed)
            {
                _ = Fmod.SetUserData(instance, IntPtr.Zero);
                handle.Free();
                sounds.Dispose();
            }
        }
        catch (Exception)
        {
            // A stem stays silent.
        }

        return Fmod.Ok;
    }
}
