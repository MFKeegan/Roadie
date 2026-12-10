using System.Reflection;
using HarmonyLib;

namespace Roadie.Quickplay;

/// <summary>Uses the game's own objects by name (see <see cref="GameNames"/>).</summary>
internal static class Game
{
    public static Type Class(string assembly, string type) =>
        Type.GetType(type + ", " + assembly, throwOnError: false) ?? throw new InvalidOperationException("the game has no " + type);

    public static object? Get(object target, string property) => Property(target.GetType(), property).GetValue(target);

    public static void Set(object target, string property, object? value) => Property(target.GetType(), property).SetValue(target, value);

    public static object? GetStatic(Type type, string property) => Property(type, property).GetValue(null);

    public static void SetStatic(Type type, string property, object? value) => Property(type, property).SetValue(null, value);

    public static object? Call(object target, string method, params object?[] arguments) =>
        Method(target.GetType(), method, arguments.Length).Invoke(target, BindingFlags.DoNotWrapExceptions, null, arguments, null);

    public static object? CallStatic(MethodBase method, params object?[] arguments) =>
        method.Invoke(null, BindingFlags.DoNotWrapExceptions, null, arguments, null);

    public static MethodInfo Method(Type type, string name, int parameters, Func<ParameterInfo[], bool>? match = null) =>
        AccessTools.GetDeclaredMethods(type).FirstOrDefault(m => m.Name == name && m.GetParameters() is var p && p.Length == parameters && match?.Invoke(p) != false)
        ?? (type.BaseType is { } b ? Method(b, name, parameters, match) : throw new InvalidOperationException("the game has no " + name));

    /// <summary>One of the objects the game keeps for its whole run.</summary>
    public static object Global(string name) =>
        GetStatic(Class(GameNames.CommonAssembly, GameNames.Globals), name) ?? throw new InvalidOperationException("the game has no " + name + " yet");

    public static string? SongId(object? songEntry) => songEntry == null ? null : Get(songEntry, "Id") as string;

    public static bool InRoom() => Get(Global("Social"), "IsInRoom") is true;

    private static PropertyInfo Property(Type type, string name) =>
        AccessTools.Property(type, name) ?? throw new InvalidOperationException("the game has no " + type.Name + "." + name);
}
