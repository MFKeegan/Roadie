namespace UnityEngine.InputSystem;

/// <summary>A set of controls. The real class sits on ScriptableObject.</summary>
public class InputActionAsset : UnityEngine.Object
{
    public InputActionAsset(IntPtr pointer)
        : base(pointer)
    {
    }

    public static InputActionAsset FromJson(string json) => throw null;

    public string ToJson() => throw null;

    public void Enable() => throw null;

    public InputAction FindAction(string actionNameOrId, bool throwIfNotFound) => throw null;

    public InputActionMap FindActionMap(string nameOrId, bool throwIfNotFound) => throw null;
}

public sealed class InputActionMap : Il2CppSystem.Object
{
    public InputActionMap(IntPtr pointer)
        : base(pointer)
    {
    }

    public bool enabled => throw null;

    public void Enable() => throw null;

    public void Disable() => throw null;
}

public sealed class InputAction : Il2CppSystem.Object
{
    public InputAction(IntPtr pointer)
        : base(pointer)
    {
    }

    public bool IsPressed() => throw null;
}

public static class InputActionSetupExtensions
{
    public static BindingSyntax AddBinding(InputAction action, string path, string interactions, string processors, string groups) => throw null;

    /// <summary>A struct in Unity, but a class as Il2CppInterop exposes it.</summary>
    public sealed class BindingSyntax : Il2CppSystem.Object
    {
        public BindingSyntax(IntPtr pointer)
            : base(pointer)
        {
        }
    }
}

public static class InputActionRebindingExtensions
{
    public static void ApplyBindingOverride(InputAction action, int bindingIndex, string path) => throw null;

    public static void RemoveBindingOverride(InputAction action, int bindingIndex) => throw null;
}
