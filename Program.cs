using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static Raylib_cs.KeyboardKey;

if (args.Contains("--test")) return Checks.Run();

#if BROWSER
InitWindow(640, 1136, "Run Bun Bun Run");
#else
Directory.SetCurrentDirectory(AppContext.BaseDirectory);
SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint);
InitWindow(450, 799, "Run Bun Bun Run");
SetWindowMinSize(240, 426);
SetExitKey(KeyboardKey.Null);
SetTargetFPS(120);
var icon = LoadImage("assets/icon.png");
SetWindowIcon(icon);
UnloadImage(icon);
#endif
InitAudioDevice();
var sounds = new Dictionary<Cue, Sound>();
if (IsAudioDeviceReady())
    foreach (Cue cue in Enum.GetValues<Cue>())
    {
        var sound = LoadSound($"assets/{cue.ToString().ToLowerInvariant()}.wav");
        SetSoundVolume(sound, cue == Cue.Jump ? .35f : .65f);
        sounds.Add(cue, sound);
    }

var saved = SaveData.Load();
int best = saved.Best, song = saved.Song;
bool muted = saved.Muted;
var game = new Climb(Random.Shared.Next(), cue =>
{
    if (muted || !sounds.TryGetValue(cue, out var snd)) return;
    if (cue == Cue.Jump) SetSoundPitch(snd, .9f + Random.Shared.NextSingle() * .23f);
    PlaySound(snd);
});
bool paused = game.Restore(saved.Run);
void Save()
{
    best = Math.Max(best, game.Score);
    new SaveData(best, muted, song, game.Snapshot()).Write();
}
var art = new Art(game);
var music = new Soundtrack(song);
double showSongUntil = 0;
float accumulator = 0;
var presses = new HashSet<KeyboardKey>();
double previous = GetTime(), lastDraw = -1;
bool wasStatic = false, wasHovered = false;
void Frame()
{
    // Read queued events so even a press and release in one frame registers.
    presses.Clear();
    for (var key = GetKeyPressed(); key != 0; key = GetKeyPressed())
        presses.Add((KeyboardKey)key);
    var scale = Math.Min(GetScreenWidth() / 320f, GetScreenHeight() / 568f);
    var offset = (new Vector2(GetScreenWidth(), GetScreenHeight()) - new Vector2(320, 568) * scale) / 2;
    var mouse = (GetMousePosition() - offset) / scale;
    bool tap = IsMouseButtonPressed(MouseButton.Left) && mouse is { X: >= 0 and < 320, Y: >= 0 and < 568 };
    bool menu = game.State is Phase.Title or Phase.Result;
#if BROWSER
    tap = Browser.Pointer.HasValue;
    if (Browser.Pointer is { } point) mouse = point;
    Browser.Pointer = null;
#endif
    if (presses.Contains(B) || (menu && tap && CheckCollisionPointRec(mouse, Art.SongButton)))
    {
        music.Next();
        song = music.Index;
        showSongUntil = GetTime() + 1.6;
        tap = false;
        Save();
    }
    if (presses.Contains(M) || (!menu && tap && mouse is { X: > 262, Y: < 55 }))
    {
        muted = !muted;
        if (muted) foreach (var sound in sounds.Values) StopSound(sound);
        tap = false;
        Save();
    }
    if (menu)
    {
        if ((game.State == Phase.Title || game.Age > .32f) &&
            ((tap && CheckCollisionPointRec(mouse, art.Button)) || presses.Contains(Enter) || presses.Contains(Space) || presses.Contains(R)))
            game.Start();
    }
    else if (paused && presses.Contains(R))
    {
        game.Start();
        paused = false;
        Save();
    }
    else if (presses.Contains(P) || presses.Contains(Escape) || (paused && (tap || presses.Contains(Space))))
    {
        paused = !paused;
        if (paused) Save();
    }
    else if (!paused)
    {
        if (tap) game.Move(mouse.X < 160 ? Lane.Left : Lane.Right);
        if (presses.Contains(A) || presses.Contains(Left)) game.Move(Lane.Left);
        if (presses.Contains(D) || presses.Contains(Right)) game.Move(Lane.Right);
        if (presses.Contains(W) || presses.Contains(Up) || presses.Contains(Space)) game.Move(game.Side);
        if (presses.Contains(S) || presses.Contains(Down)) game.Drop();
    }

    double now = GetTime();
    float dt = (float)Math.Min(.1, now - previous);
    previous = now;
    if (!paused) accumulator += dt;
    while (accumulator >= Climb.Tick)
    {
        var before = game.State;
        game.Update();
        accumulator -= Climb.Tick;
        if (game.State == Phase.Splash && before != Phase.Splash) Save();
    }
    music.Update(game, paused, muted, dt);

    // Keep polling at gameplay speed and feeding the music streams while a
    // static screen is displayed. Refresh periodically for window exposure.
    bool still = paused || game.State == Phase.Title || (game.State == Phase.Result && game.Age > .35f);
    bool hovered = menu && CheckCollisionPointRec(mouse, art.Button);
    if (still && wasStatic && hovered == wasHovered && !IsWindowResized()
        && now - lastDraw < .25 && !tap && presses.Count == 0)
    {
#if !BROWSER
        Thread.Sleep(8);
#endif
        PollInputEvents();
        return;
    }
    lastDraw = now;
    wasStatic = still;
    wasHovered = hovered;
    BeginDrawing();
    ClearBackground(new Color(12, 9, 19, 255));
    BeginScissorMode((int)offset.X, (int)offset.Y, (int)Math.Ceiling(320 * scale), (int)Math.Ceiling(568 * scale));
    BeginMode2D(new Camera2D(offset, Vector2.Zero, 0, scale));
    art.Draw(mouse, paused, muted, best);
    if (menu || paused || now < showSongUntil) art.DrawSong(music.Name, muted, menu || paused);
    EndMode2D();
    EndScissorMode();
    EndDrawing();
}
#if BROWSER
Browser.Draw = Frame;
Browser.Save = () =>
{
    if (game.InRun) paused = true;
    Save();
};
#else
while (!WindowShouldClose()) Frame();
Save();
art.Dispose();
music.Dispose();
foreach (var sound in sounds.Values) UnloadSound(sound);
if (IsAudioDeviceReady()) CloseAudioDevice();
CloseWindow();
#endif
return 0;
