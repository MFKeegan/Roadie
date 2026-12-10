using System.Reflection;
using HarmonyLib;

namespace Roadie;

/// <summary>Finds the game methods listed in <see cref="GameNames"/>.</summary>
internal static class GameMethods
{
    /// <summary>The methods, keyed "Class.Method", or null if one is missing (which is logged,
    /// with <paramref name="without"/> saying what the player loses).</summary>
    public static Dictionary<string, MethodBase>? Find(
        IEnumerable<(string Assembly, string Type, string Method, int Parameters)> wanted, string without, ILog log)
    {
        var methods = new Dictionary<string, MethodBase>();
        foreach (var (assembly, type, method, parameters) in wanted)
        {
            var found = Type.GetType(type + ", " + assembly, throwOnError: false) is { } t
                ? AccessTools.GetDeclaredMethods(t).FirstOrDefault(m => m.Name == method && m.GetParameters().Length == parameters)
                : null;
            if (found == null)
            {
                log.Warn("Can't find " + type + "." + method + " in the game (it may have updated): " + without);
                return null;
            }

            methods[type + "." + method] = found;
        }

        return methods;
    }
}
