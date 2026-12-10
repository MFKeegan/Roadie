namespace UnityEngine;

public sealed class GUI : Il2CppSystem.Object
{
    public GUI(IntPtr pointer)
        : base(pointer)
    {
    }

    public static void Label(Rect position, string text, GUIStyle style) => throw null;

    public static void DrawTexture(Rect position, Texture image) => throw null;
}

public sealed class GUIStyle : Il2CppSystem.Object
{
    public GUIStyle(IntPtr pointer)
        : base(pointer)
    {
    }

    public GUIStyle()
        : base(IntPtr.Zero) => throw null;

    public int fontSize { get => throw null; set => throw null; }

    public bool wordWrap { get => throw null; set => throw null; }

    public bool richText { get => throw null; set => throw null; }

    public GUIStyleState normal { get => throw null; set => throw null; }

    public Vector2 CalcSize(GUIContent content) => throw null;
}

public class GUIContent : Il2CppSystem.Object
{
    public GUIContent(IntPtr pointer)
        : base(pointer)
    {
    }

    public GUIContent(string text)
        : base(IntPtr.Zero) => throw null;
}

public sealed class GUIStyleState : Il2CppSystem.Object
{
    public GUIStyleState(IntPtr pointer)
        : base(pointer)
    {
    }

    public Color textColor { get => throw null; set => throw null; }
}
