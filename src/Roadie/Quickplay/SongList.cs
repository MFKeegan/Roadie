using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Roadie.Library;

namespace Roadie.Quickplay;

/// <summary>Puts the player's songs in the game's song list while its music library is open,
/// and takes them out again at the main menu and in online rooms, so the rest of the game
/// (tours, matchmaking) only ever sees its own songs.</summary>
internal static class SongList
{
    private static GameContext? _ctx;
    private static List<object>? _gameSongs;
    private static List<object> _hiddenSongs = new();
    private static HashSet<string> _gameGenres = new();

    /// <summary>The list Roadie last gave the game, and what's in it (null: only the game's songs).</summary>
    private static Il2CppObjectBase? _ours;
    private static SongLibrary? _shown;

    /// <summary>Stands in for a custom song where the game looks up its files. Only its album
    /// art is ever used, for the song that's selected.</summary>
    private static Il2CppObjectBase? _node;

    /// <summary>The library the game's list was made from. A rescan doesn't change it until the
    /// list is opened again.</summary>
    public static SongLibrary Current => _shown ?? _ctx?.App.Library ?? SongLibrary.Empty;

    public static bool HasCustomSongs => _shown != null;

    public static void Install(HarmonyLib.Harmony harmony, GameContext ctx, IReadOnlyDictionary<string, MethodBase> methods)
    {
        _ctx = ctx;
        void Patch(string type, string method, string prefix) =>
            harmony.Patch(methods[type + "." + method], prefix: new HarmonyMethod(typeof(SongList), prefix));

        Patch(GameNames.MainMenu, "Start", nameof(BeforeMainMenu));
        Patch(GameNames.MusicLibrary, "OnEnable", nameof(BeforeMusicLibrary));
        Patch(GameNames.MusicLibrary, "SongEntrySelected", nameof(BeforeSongSelected));
        Patch(GameNames.SongManager, "GetSongNode", nameof(BeforeGetSongNode));
    }

    private static void BeforeMainMenu() => Show(null);

    /// <summary>Every time the library opens: the game keeps the screen between visits, and by
    /// now there may have been a rescan, or the player may be in an online room. The screen
    /// fills its list right after this.</summary>
    private static void BeforeMusicLibrary(object __instance)
    {
        try
        {
            if (Show(Game.InRoom() ? null : _ctx?.App.Library))
            {
                UseNewList(__instance);
            }
        }
        catch (Exception e)
        {
            _ctx?.Log.Warn("Couldn't tell whether the game is online, so custom songs aren't in the list: " + e.Message);
            Show(null);
        }
    }

    /// <returns>Whether the game has a new list.</returns>
    private static bool Show(SongLibrary? library)
    {
        if (_ctx == null)
        {
            return false;
        }

        if (library?.Songs.Count == 0)
        {
            library = null;
        }

        try
        {
            var manager = Game.Global("Songs");
            if (Game.Get(manager, "Cache") is not { } container)
            {
                return false;
            }

            if (((Il2CppObjectBase)container).Pointer != _ours?.Pointer)
            {
                // The game made this one itself.
                _gameSongs = ((IEnumerable)Game.Get(container, "_songList")!).Cast<object>().ToList();
                var listed = _gameSongs.Select(Game.SongId).ToHashSet();
                _hiddenSongs = Values(Game.Get(container, "SongsByID")!).Where(s => !listed.Contains(Game.SongId(s))).ToList();
                _gameGenres = Items(Game.Get(Game.Get(container, "GenreFilters")!, "_filters")!).Select(f => (string)Game.Get(f, "Name")!).ToHashSet();
                _shown = null;
            }

            if (ReferenceEquals(library, _shown) || _gameSongs == null)
            {
                return false;
            }

            var time = Stopwatch.StartNew();
            var made = Make(library);
            Game.Set(manager, "Cache", made);
            _ours = (Il2CppObjectBase)made;
            _shown = library;
            _ctx.Log.Info(library == null
                ? "The song list has only the game's songs"
                : string.Format(CultureInfo.InvariantCulture, "Added {0} custom song(s) to the song list in {1} ms", library.Songs.Count, time.ElapsedMilliseconds));

            // The game leaves songs out without saying so.
            var expected = _gameSongs.Count + (library?.Songs.Count ?? 0);
            if (Game.Call(made, "GetNumFilteredSongs") is int showing && showing != expected)
            {
                _ctx.Log.Warn(string.Format(CultureInfo.InvariantCulture, "The game only shows {0} of the {1} songs in its list", showing, expected));
            }

            return true;
        }
        catch (Exception e)
        {
            _ctx.Log.Error("Couldn't change the song list: " + e);
            return false;
        }
    }

    /// <summary>The library's filter buttons and search results still belong to the old list.</summary>
    private static void UseNewList(object screen)
    {
        try
        {
            var list = Game.Get(Game.Global("Songs"), "Cache")!;
            if (Game.Get(screen, "_sortingAndFilteringMenu") is { } menu)
            {
                var button = Game.Class(GameNames.ScenesAssembly, GameNames.FilterButton);
                foreach (var property in menu.GetType().GetProperties().Where(p => p.PropertyType == button))
                {
                    // Buttons that haven't been shown yet don't have a group.
                    if (property.GetValue(menu) is { } b && Game.Get(b, "Group") is { } group)
                    {
                        Game.Set(b, "Group", Game.Call(list, "GetFilterGroup", Game.Get(group, "FilterType")));
                    }
                }
            }

            if (Game.Get(screen, "_songList") is { } songs
                && Game.Get(songs, "_searching") is { } search
                && Game.Get(search, "Argument") is string { Length: > 0 } text)
            {
                Game.Set(search, "Argument", text); // searches again
            }
        }
        catch (Exception e)
        {
            _ctx?.Log.Warn("Filters and search may not find every song until the game is restarted: " + e.Message);
        }
    }

    /// <summary>Has the game build a song list, the way it builds its own from its files.</summary>
    private static object Make(SongLibrary? library)
    {
        var type = Game.Class(GameNames.SongAssembly, GameNames.SongContainer);
        var load = Game.Method(type, "LoadManifest", 5);
        var sort = Game.Method(type, "SortEntries", 3);

        // songs, hidden songs, genres and sources: collections it adds to
        var collections = load.GetParameters().Skip(1).Select(p => Activator.CreateInstance(p.ParameterType)!).ToArray();
        var (songs, hidden, genres, sources) = (collections[0], collections[1], collections[2], collections[3]);
        AddAll(songs, _gameSongs!);
        AddAll(hidden, _hiddenSongs);
        Game.CallStatic(load, ParseJson(SongManifest.Write(library?.Songs ?? Array.Empty<LibrarySong>(), _gameGenres)), songs, hidden, genres, sources);

        // Sorting gives each song its genres in the new list, after those from the old one.
        var oldGenres = _gameSongs!.Select(s => Game.Get(s, "GenreFilters")!).Select(g => (Genres: g, Count: (int)Game.Get(g, "Count")!)).ToList();
        var made = Game.CallStatic(sort, Game.Call(songs, "ToArray"), hidden, genres) ?? throw new InvalidOperationException("the game made no song list");
        foreach (var (songGenres, count) in oldGenres.Where(g => (int)Game.Get(g.Genres, "Count")! > g.Count))
        {
            Game.Call(songGenres, "RemoveRange", 0, count);
        }

        // The game translates genre names, and shows a code for those it has no translation of.
        foreach (var section in Items(Game.Get(made, "_genreSections")!).Where(s => !_gameGenres.Contains((string)Game.Get(s, "Name")!)))
        {
            Game.Set(section, "_RequiresLocalization_k__BackingField", false);
        }

        return made;
    }

    private static IEnumerable<object> Items(object list)
    {
        var get = Game.Method(list.GetType(), "get_Item", 1);
        var count = (int)Game.Get(list, "Count")!;
        for (var i = 0; i < count; i++)
        {
            yield return get.Invoke(list, new object[] { i })!;
        }
    }

    private static object ParseJson(string json)
    {
        var parse = Game.Method(Game.Class(GameNames.JsonAssembly, GameNames.JsonNode), "Parse", 3, p => p[0].ParameterType == typeof(string));
        var options = parse.GetParameters().Skip(1).Select(p => Activator.CreateInstance(p.ParameterType)).ToArray();
        return Game.CallStatic(parse, json, options[0], options[1]) ?? throw new InvalidOperationException("the game couldn't read the songs");
    }

    private static void AddAll(object list, List<object> items)
    {
        var add = Game.Method(list.GetType(), "Add", 1);
        foreach (var item in items)
        {
            add.Invoke(list, new[] { item });
        }
    }

    private static IEnumerable<object> Values(object dictionary)
    {
        var entries = Game.Call(dictionary, "GetEnumerator")!;
        while (Game.Call(entries, "MoveNext") is true)
        {
            if (Game.Get(Game.Get(entries, "Current")!, "Value") is { } value)
            {
                yield return value;
            }
        }
    }

    private static void BeforeSongSelected(object? __0)
    {
        try
        {
            if (Current.Find(Game.SongId(__0)) is { } song)
            {
                Game.Set(Node(), "AlbumArt", AlbumArt.Load(song.Song, _ctx!.Log));
            }
        }
        catch (Exception e)
        {
            _ctx?.Log.Debug("Couldn't show a song's album art: " + e.Message);
        }
    }

    private static bool BeforeGetSongNode(string __0, ref object? __result)
    {
        if (!LibrarySong.IsCustom(__0))
        {
            return true;
        }

        try
        {
            __result = Node();
        }
        catch (Exception e)
        {
            __result = null;
            _ctx?.Log.Warn("Couldn't stand in for a song's files: " + e.Message);
        }

        return false;
    }

    /// <summary>Made without running the class's constructor, which opens the game's song
    /// files. It's kept for good, because letting go of one closes them.</summary>
    private static Il2CppObjectBase Node()
    {
        if (_node == null)
        {
            var type = Game.Class(GameNames.CommonAssembly, GameNames.SongNode);
            var native = (IntPtr)typeof(Il2CppClassPointerStore<>).MakeGenericType(type)
                .GetField("NativeClassPtr", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
            _node = (Il2CppObjectBase)Activator.CreateInstance(type, IL2CPP.il2cpp_object_new(native))!;
        }

        return _node;
    }
}
