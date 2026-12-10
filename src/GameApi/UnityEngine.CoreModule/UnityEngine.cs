using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace UnityEngine;

public enum HideFlags
{
    None = 0,
    DontSave = 52,
    HideAndDontSave = 61,
}

public class Object : Il2CppSystem.Object
{
    public Object(IntPtr pointer)
        : base(pointer)
    {
    }

    /// <summary>False once Unity has destroyed the object.</summary>
    public static implicit operator bool(Object exists) => throw null;

    public string name { get => throw null; set => throw null; }

    public HideFlags hideFlags { get => throw null; set => throw null; }

    public static T Instantiate<T>(T original, Transform parent)
        where T : Object => throw null;

    public static void DestroyImmediate(Object obj) => throw null;
}

public class Component : Object
{
    public Component(IntPtr pointer)
        : base(pointer)
    {
    }

    public Transform transform => throw null;

    public GameObject gameObject => throw null;

    public T GetComponentInChildren<T>(bool includeInactive) => throw null;

    public Il2CppArrayBase<T> GetComponentsInChildren<T>(bool includeInactive) => throw null;
}

public sealed class GameObject : Object
{
    public GameObject(IntPtr pointer)
        : base(pointer)
    {
    }

    public Transform transform => throw null;

    public bool activeSelf => throw null;

    public void SetActive(bool value) => throw null;

    public T GetComponentInChildren<T>(bool includeInactive) => throw null;

    public Il2CppArrayBase<T> GetComponentsInChildren<T>(bool includeInactive) => throw null;
}

public class Transform : Component
{
    public Transform(IntPtr pointer)
        : base(pointer)
    {
    }

    public Transform parent => throw null;

    public Vector3 localPosition { get => throw null; set => throw null; }

    public int childCount => throw null;

    public int GetSiblingIndex() => throw null;

    public void SetSiblingIndex(int index) => throw null;

    public Transform Find(string n) => throw null;

    public Transform GetChild(int index) => throw null;
}

public class Texture : Object
{
    public Texture(IntPtr pointer)
        : base(pointer)
    {
    }
}

public sealed class Texture2D : Texture
{
    public Texture2D(IntPtr pointer)
        : base(pointer)
    {
    }

    public Texture2D(int width, int height)
        : base(IntPtr.Zero) => throw null;

    public void SetPixel(int x, int y, Color color) => throw null;

    public void Apply() => throw null;
}

public sealed class Screen : Il2CppSystem.Object
{
    public Screen(IntPtr pointer)
        : base(pointer)
    {
    }

    public static int width => throw null;

    public static int height => throw null;
}

[StructLayout(LayoutKind.Sequential)]
public struct Rect
{
    public float m_XMin;
    public float m_YMin;
    public float m_Width;
    public float m_Height;

    public Rect(float x, float y, float width, float height) => throw null;
}

[StructLayout(LayoutKind.Sequential)]
public struct Vector3
{
    public float x;
    public float y;
    public float z;
}

[StructLayout(LayoutKind.Sequential)]
public struct Vector2
{
    public float x;
    public float y;
}

[StructLayout(LayoutKind.Sequential)]
public struct Color
{
    public float r;
    public float g;
    public float b;
    public float a;

    public Color(float r, float g, float b, float a) => throw null;
}
