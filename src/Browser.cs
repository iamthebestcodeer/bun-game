#if BROWSER
using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("browser")]
public static partial class Browser
{
    internal static Action Draw = null!, Save = null!;
    internal static Vector2? Pointer;
    /// <summary>The site is showing something between climbs, such as an ad.</summary>
    internal static bool Resting;
    internal static int Width = 960, Height = 720;
    [JSExport] public static void Tap(double x, double y) => Pointer = new((float)x, (float)y);
    [JSExport] public static void Frame() => Draw();
    [JSExport] public static void Suspend() => Save();
    /// <summary>Silence everything, whatever the player's own settings say.</summary>
    [JSExport] public static void Hush(bool on) => Raylib_cs.Raylib.SetMasterVolume(on ? 0 : 1);
    [JSExport] public static void Rested() => Resting = false;
    /// <param name="sharp">Canvas pixels to a page pixel.</param>
    [JSExport] public static void Resize(int width, int height, double sharp)
    {
        Kit.Sharp = (float)sharp;
        (Width, Height) = (width, height);
        if (Draw != null) Raylib_cs.Raylib.SetWindowSize(width, height);
    }
    /// <summary>Tell the site when the player is busy climbing.</summary>
    [JSImport("playing", "host")] internal static partial void Playing(bool on);
    /// <summary>Offer the site a break between climbs. True when it takes it, and Rested follows.</summary>
    [JSImport("rest", "host")] internal static partial bool Rest();
    [JSImport("read", "storage")] internal static partial string Read(string key);
    [JSImport("write", "storage")] internal static partial void Write(string key, string value);
}
#endif
