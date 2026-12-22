using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;
using static Raylib_cs.Raylib;

if (args.Contains("--test")) return Checks.Run();
if (args.Contains("--tune")) return Bot.Tune();

#if BROWSER
InitWindow(Browser.Width, Browser.Height, "Run Bun Bun Run");
#else
Directory.SetCurrentDirectory(AppContext.BaseDirectory);
SetTraceLogLevel(TraceLogLevel.Warning);
SetConfigFlags(ConfigFlags.ResizableWindow | (args.Contains("--uncapped") ? 0 : ConfigFlags.VSyncHint));
InitWindow(960, 720, "Run Bun Bun Run");
int Option(string name, int fallback) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length && int.TryParse(args[i + 1], out int v) ? v : fallback;
{
    // Open tall enough to see far up the shaft, whatever the monitor.
    int monitor = GetCurrentMonitor(), tall = (int)(GetMonitorHeight(monitor) * .84f), wide = Math.Min((int)(tall * 1.25f), (int)(GetMonitorWidth(monitor) * .92f));
    (wide, tall) = (Option("--width", wide), Option("--height", tall));
    if (tall > 200) SetWindowSize(wide, tall);
    var corner = GetMonitorPosition(monitor);
    SetWindowPosition((int)corner.X + (GetMonitorWidth(monitor) - wide) / 2, (int)corner.Y + (GetMonitorHeight(monitor) - tall) / 2);
}
SetWindowMinSize(240, 426);
SetExitKey(KeyboardKey.Null);
var icon = LoadImage("assets/icon.png");
SetWindowIcon(icon);
UnloadImage(icon);
#endif
#if !BROWSER
if (args.Contains("--bake"))
{
    // Developer tool: --bake assets-folder redraws the letter sheet.
    Type.Bake(args[Array.IndexOf(args, "--bake") + 1]);
    CloseWindow();
    return 0;
}
#endif
InitAudioDevice();
var app = new App();
#if !BROWSER
// Logging out or being stopped by the system still saves the climb.
using var stopped = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; app.Close(); });
using var hungUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, c => { c.Cancel = true; app.Close(); });
#endif
#if BROWSER
Browser.Draw = () =>
{
    var tap = Browser.Pointer;
    Browser.Pointer = null;
    app.Frame(tap);
};
Browser.Save = app.Suspend;
#else
int soak = Option("--soak", 0), result = 0;
int shots = Array.IndexOf(args, "--shot");
if (shots >= 0) Capture(args[shots + 1]);
else if (soak > 0) result = app.Soak(soak);
else while (!WindowShouldClose() && !app.Closing) app.Frame(null);
app.Dispose();
if (IsAudioDeviceReady())
{
    // A sound driver that has stalled never answers, and quitting must not wait for it.
    var quiet = new Thread(CloseAudioDevice) { IsBackground = true };
    quiet.Start();
    quiet.Join(1000);
}
CloseWindow();
if (result != 0) return result;

// Developer tool: --shot folder --at floor --seed n --frames n --every n --screen name --bare
// A folder ending in .rgba is a file, or a pipe to a video encoder, and gets the raw pixels.
void Capture(string folder)
{
    SetMasterVolume(0);
    using var film = folder.EndsWith(".rgba") ? File.OpenWrite(folder) : null;
    if (film == null) Directory.CreateDirectory(folder);
    app.Bare = args.Contains("--bare");
    int named = Array.IndexOf(args, "--screen");
    app.Rehearse(Option("--at", 0), (uint)Option("--seed", 5), named < 0 ? Screen.Play : Enum.Parse<Screen>(args[named + 1], true), Option("--detail", 2), Math.Clamp(Option("--map", 0), 0, Courses.All.Length - 1));
    int frames = Option("--frames", 240), every = Option("--every", 60);
    var times = new List<double>();
    int settled = 0;
    for (int i = 1; i <= frames; i++)
    {
        double before = GetTime();
        Meter.Begin();
        app.Frame(null);
        times.Add((GetTime() - before) * 1000);
        if (i == 60) settled = i;
        if (every == 0 || i % every != 0) continue;
        var image = LoadImageFromScreen();
        if (film == null) ExportImage(image, Path.Combine(folder, $"{i:0000}.png"));
        else unsafe { film.Write(new ReadOnlySpan<byte>(image.Data, image.Width * image.Height * 4)); }
        UnloadImage(image);
    }
    times.Sort();
    Console.WriteLine($"{GetScreenWidth()}x{GetScreenHeight()}  median {times[times.Count / 2]:0.00} ms  p99 {times[times.Count * 99 / 100]:0.00} ms");
    static string Middle(List<double> t) { t.Sort(); return t.Count == 0 ? "-" : $"{t[t.Count / 2]:0.000} (p99 {t[t.Count * 99 / 100]:0.000})"; }
    var garbage = Meter.Garbage.Skip(settled).Order().ToList();
    Console.WriteLine($"cpu {Middle(Meter.Work)}  with gpu {Middle(Meter.Whole)} ms  garbage {garbage.DefaultIfEmpty().Average():0} bytes a frame, {garbage.Count(g => g == 0) * 100 / Math.Max(1, garbage.Count)}% of frames make none");
}
#endif
return 0;
