using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using Roadie.E2E.Support;

namespace Roadie.E2E;

/// <summary>Roadie.dll is compiled against small stand-ins for the Unity API (src/GameApi)
/// and finds the game's own classes by name (GameNames), so nothing checks at compile time
/// that they match the game. These tests do, against the assemblies MelonLoader generated
/// for the installed game (MelonLoader\Il2CppAssemblies), and run when the game is set up
/// for development (scripts/dev-install.ps1 writes local.props) or ROADIE_GAME_DIR points
/// at it. Run them after a game update.</summary>
public class GameApiTests
{
    private static readonly Dictionary<string, Version> StandIns = new()
    {
        ["Il2CppEliteSDF"] = new Version(0, 0, 0, 0),
        ["Il2Cppmscorlib"] = new Version(4, 0, 0, 0),
        ["UnityEngine.CoreModule"] = new Version(0, 0, 0, 0),
        ["UnityEngine.IMGUIModule"] = new Version(0, 0, 0, 0),
        ["Unity.TextMeshPro"] = new Version(0, 0, 0, 0),
        ["Unity.InputSystem"] = new Version(1, 19, 0, 0),
    };

    private static string ModDll => (ReleaseFixture.Current ?? throw new InvalidOperationException("release fixture not created")).ModDll;

    private static string? GameAssemblies()
    {
        var game = Environment.GetEnvironmentVariable("ROADIE_GAME_DIR");
        var props = Repo.Path("local.props");
        if (string.IsNullOrEmpty(game) && File.Exists(props))
        {
            game = Regex.Match(File.ReadAllText(props), "<RoadieGameDir>(.*?)</RoadieGameDir>").Groups[1].Value
                .Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&apos;", "'").Replace("&quot;", "\"");
        }

        var dir = string.IsNullOrEmpty(game) ? null : Path.Combine(game, "MelonLoader", "Il2CppAssemblies");
        return dir != null && File.Exists(Path.Combine(dir, "UnityEngine.CoreModule.dll")) ? dir : null;
    }

    private static string RequireGame()
    {
        var dir = GameAssemblies();
        Assert.SkipWhen(dir == null, "needs the game: run scripts/dev-install.ps1 and start the game once, or set ROADIE_GAME_DIR");
        return dir!;
    }

    [Fact]
    public void Stand_in_versions_stay_fixed_in_a_release_build()
    {
        // .NET won't load an assembly older than the one referenced, so these mustn't follow
        // the release version (the fixture builds with 9.9.9-e2e).
        using var mod = new Meta(ModDll);
        var refs = mod.Md.AssemblyReferences.Select(mod.Md.GetAssemblyReference)
            .ToDictionary(r => mod.Md.GetString(r.Name), r => r.Version);
        foreach (var (name, version) in StandIns)
        {
            if (refs.TryGetValue(name, out var v))
            {
                Assert.Equal(version, v);
            }
        }

        Assert.Contains("UnityEngine.CoreModule", refs.Keys);
        Assert.Contains("UnityEngine.IMGUIModule", refs.Keys);
    }

    [Fact]
    public void Referenced_assembly_versions_are_ones_the_game_has()
    {
        var game = RequireGame();
        using var mod = new Meta(ModDll);
        foreach (var r in mod.Md.AssemblyReferences.Select(mod.Md.GetAssemblyReference))
        {
            var name = mod.Md.GetString(r.Name);
            var real = Path.Combine(game, name + ".dll");
            if (StandIns.ContainsKey(name))
            {
                Assert.True(r.Version <= AssemblyName.GetAssemblyName(real).Version, name + " " + r.Version + " is newer than the game's");
            }
        }
    }

    [Fact]
    public void Every_unity_type_and_member_roadie_uses_is_in_the_game()
    {
        var game = RequireGame();
        using var mod = new Meta(ModDll);
        var md = mod.Md;
        var real = new Dictionary<string, Meta>();
        Meta Real(string name) => real.TryGetValue(name, out var a) ? a : real[name] = new Meta(Path.Combine(game, name + ".dll"));

        try
        {
            var problems = new List<string>();
            var checkedMembers = 0;
            foreach (var handle in md.TypeReferences)
            {
                if (StandInOf(md, handle) is not { } assembly)
                {
                    continue;
                }

                var name = Meta.RefName(md, handle);
                if (Real(assembly).FindType(name) == null)
                {
                    problems.Add("missing type " + name + " in " + assembly);
                }
            }

            foreach (var handle in md.MemberReferences)
            {
                var member = md.GetMemberReference(handle);
                if (member.Parent.Kind != HandleKind.TypeReference || StandInOf(md, (TypeReferenceHandle)member.Parent) is not { } assembly)
                {
                    continue;
                }

                var type = Meta.RefName(md, (TypeReferenceHandle)member.Parent);
                var wanted = mod.Describe(member);
                checkedMembers++;
                if (!Real(assembly).HasMember(type, wanted, Real))
                {
                    problems.Add("missing " + type + "::" + wanted);
                }
            }

            Assert.Empty(problems);
            Assert.True(checkedMembers > 20, "only " + checkedMembers + " members checked");
        }
        finally
        {
            foreach (var a in real.Values)
            {
                a.Dispose();
            }
        }
    }

    [Fact]
    public void Stand_in_structs_have_the_games_layout()
    {
        // Rect and Color are passed by value, so their fields must match exactly.
        var game = RequireGame();
        using var real = new Meta(Path.Combine(game, "UnityEngine.CoreModule.dll"));
        using var standIn = new Meta(StandInPath("UnityEngine.CoreModule"));
        foreach (var name in new[] { "UnityEngine.Rect", "UnityEngine.Color", "UnityEngine.Vector2", "UnityEngine.Vector3" })
        {
            Assert.Equal(real.Fields(name), standIn.Fields(name));
        }
    }

    [Fact]
    public void Every_game_method_roadie_patches_is_in_the_game_and_safe_to_patch()
    {
        var game = RequireGame();
        var problems = new List<string>();
        foreach (var (assembly, type, method, parameters) in GameNames.MenuMethods.Concat(GameNames.InputMethods)
            .Concat(GameNames.ScoreMethods).Concat(GameNames.SongMethods))
        {
            using var real = new Meta(Path.Combine(game, assembly + ".dll"));
            var found = real.MethodParameters(type, method).Where(p => p.Length == parameters).ToList();
            if (found.Count == 0)
            {
                problems.Add("missing " + type + "." + method + " with " + parameters + " parameter(s) in " + assembly);
            }

            // Patching a method that takes a struct by reference crashes the game.
            if (found.Any(p => p.Any(t => t.EndsWith('&'))))
            {
                problems.Add(type + "." + method + " has a by-reference parameter");
            }
        }

        // Called by name (see GameControls)
        using var common = new Meta(Path.Combine(game, GameNames.CommonAssembly + ".dll"));
        foreach (var method in new[]
        {
            "get_" + GameNames.PlayerActionsAsset, "get_" + GameNames.PlayerActionsDevice, GameNames.PlayerActionsUpdateGlyphs,
        })
        {
            if (!common.MethodParameters(GameNames.PlayerActions, method).Any(p => p.Length == 0))
            {
                problems.Add("missing " + GameNames.PlayerActions + "." + method);
            }
        }

        foreach (var (assembly, type, method, parameters) in GameNames.SongMembers)
        {
            using var real = new Meta(Path.Combine(game, assembly + ".dll"));
            if (!real.MethodParameters(type, method).Any(p => p.Length == parameters))
            {
                problems.Add("missing " + type + "." + method + " with " + parameters + " parameter(s) in " + assembly);
            }
        }

        Assert.Empty(problems);
    }

    /// <summary>The stand-in as built with these tests (the project references it).</summary>
    private static string StandInPath(string name) => Path.Combine(AppContext.BaseDirectory, name + ".dll");

    private static string? StandInOf(MetadataReader md, TypeReferenceHandle handle)
    {
        var scope = md.GetTypeReference(handle).ResolutionScope;
        while (scope.Kind == HandleKind.TypeReference)
        {
            scope = md.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        }

        if (scope.Kind != HandleKind.AssemblyReference)
        {
            return null;
        }

        var name = md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)scope).Name);
        return StandIns.ContainsKey(name) ? name : null;
    }

    /// <summary>An assembly's metadata, with member signatures as comparable strings.</summary>
    private sealed class Meta : IDisposable
    {
        private readonly PEReader _pe;
        private readonly Names _names;

        public Meta(string path)
        {
            _pe = new PEReader(File.OpenRead(path));
            Md = _pe.GetMetadataReader();
            _names = new Names();
        }

        public MetadataReader Md { get; }

        public void Dispose() => _pe.Dispose();

        public static string DefName(MetadataReader md, TypeDefinitionHandle h)
        {
            var t = md.GetTypeDefinition(h);
            var name = md.GetString(t.Name);
            var outer = t.GetDeclaringType();
            if (!outer.IsNil)
            {
                return DefName(md, outer) + "+" + name;
            }

            var ns = md.GetString(t.Namespace);
            return ns.Length > 0 ? ns + "." + name : name;
        }

        public static string RefName(MetadataReader md, TypeReferenceHandle h)
        {
            var t = md.GetTypeReference(h);
            var name = md.GetString(t.Name);
            if (t.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                return RefName(md, (TypeReferenceHandle)t.ResolutionScope) + "+" + name;
            }

            var ns = md.GetString(t.Namespace);
            return ns.Length > 0 ? ns + "." + name : name;
        }

        public TypeDefinitionHandle? FindType(string name)
        {
            foreach (var h in Md.TypeDefinitions)
            {
                if (DefName(Md, h) == name)
                {
                    return h;
                }
            }

            return null;
        }

        public string Describe(MemberReference member)
        {
            var name = Md.GetString(member.Name);
            if (member.GetKind() == MemberReferenceKind.Field)
            {
                return "field " + member.DecodeFieldSignature(_names, null) + " " + name;
            }

            var sig = member.DecodeMethodSignature(_names, null);
            return Method(name, sig, sig.GenericParameterCount, sig.Header.IsInstance);
        }

        /// <summary>Whether <paramref name="type"/> or one of its base classes (possibly in
        /// another assembly) declares the member, the way .NET resolves a member reference.</summary>
        public bool HasMember(string type, string wanted, Func<string, Meta> other)
        {
            if (FindType(type) is not { } h)
            {
                return false;
            }

            var t = Md.GetTypeDefinition(h);
            foreach (var m in t.GetMethods().Select(Md.GetMethodDefinition))
            {
                var sig = m.DecodeSignature(_names, null);
                if (Method(Md.GetString(m.Name), sig, m.GetGenericParameters().Count, (m.Attributes & MethodAttributes.Static) == 0) == wanted)
                {
                    return true;
                }
            }

            foreach (var f in t.GetFields().Select(Md.GetFieldDefinition))
            {
                if ("field " + f.DecodeSignature(_names, null) + " " + Md.GetString(f.Name) == wanted)
                {
                    return true;
                }
            }

            // up the class hierarchy
            if (t.BaseType.Kind == HandleKind.TypeDefinition)
            {
                return HasMember(DefName(Md, (TypeDefinitionHandle)t.BaseType), wanted, other);
            }

            if (t.BaseType.Kind == HandleKind.TypeReference)
            {
                var baseRef = (TypeReferenceHandle)t.BaseType;
                var scope = Md.GetTypeReference(baseRef).ResolutionScope;
                if (scope.Kind == HandleKind.AssemblyReference)
                {
                    var asm = Md.GetString(Md.GetAssemblyReference((AssemblyReferenceHandle)scope).Name);
                    if (StandIns.ContainsKey(asm))
                    {
                        return other(asm).HasMember(RefName(Md, baseRef), wanted, other);
                    }
                }
            }

            return false;
        }

        public List<string> Fields(string type)
        {
            var h = FindType(type) ?? throw new InvalidOperationException("no " + type);
            return Md.GetTypeDefinition(h).GetFields().Select(Md.GetFieldDefinition)
                .Where(f => (f.Attributes & FieldAttributes.Static) == 0)
                .Select(f => f.DecodeSignature(_names, null) + " " + Md.GetString(f.Name))
                .ToList();
        }

        public List<ImmutableArray<string>> MethodParameters(string type, string method) =>
            FindType(type) is { } h
                ? Md.GetTypeDefinition(h).GetMethods().Select(Md.GetMethodDefinition)
                    .Where(m => Md.GetString(m.Name) == method)
                    .Select(m => m.DecodeSignature(_names, null).ParameterTypes)
                    .ToList()
                : new List<ImmutableArray<string>>();

        private static string Method(string name, MethodSignature<string> sig, int generics, bool instance) =>
            (instance ? string.Empty : "static ") + sig.ReturnType + " " + name
            + (generics > 0 ? "`" + generics : string.Empty)
            + "(" + string.Join(", ", sig.ParameterTypes) + ")";
    }

    /// <summary>Type names without assemblies: the stand-ins and the game's assemblies
    /// name the same types.</summary>
    private sealed class Names : ISignatureTypeProvider<string, object?>
    {
        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";

        public string GetByReferenceType(string elementType) => elementType + "&";

        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
            genericType + "<" + string.Join(",", typeArguments) + ">";

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

        public string GetPinnedType(string elementType) => elementType;

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            Meta.DefName(reader, handle);

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
            Meta.RefName(reader, handle);

        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
    }
}
