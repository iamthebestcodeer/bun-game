#if BROWSER
using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("browser")]
public static partial class Browser
{
    internal static Action Draw = null!, Save = null!;
    internal static Vector2? Pointer;
    internal static int Width = 960, Height = 720;
    [JSExport] public static void Tap(double x, double y) => Pointer = new((float)x, (float)y);
    [JSExport] public static void Frame() => Draw();
    [JSExport] public static void Suspend() => Save();
    [JSExport] public static void Resize(int width, int height)
    {
        (Width, Height) = (width, height);
        if (Draw != null) Raylib_cs.Raylib.SetWindowSize(width, height);
    }
    [JSImport("read", "storage")] internal static partial string Read(string key);
    [JSImport("write", "storage")] internal static partial void Write(string key, string value);
}
#endif
