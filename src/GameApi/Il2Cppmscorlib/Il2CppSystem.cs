using Il2CppInterop.Runtime.InteropTypes;

namespace Il2CppSystem;

/// <summary>The base of every game and Unity object as Il2CppInterop exposes it.</summary>
public class Object : Il2CppObjectBase
{
    public Object(IntPtr pointer)
        : base(pointer)
    {
    }
}
