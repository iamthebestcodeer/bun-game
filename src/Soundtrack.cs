using Raylib_cs;
using static Raylib_cs.Raylib;

/// <summary>
/// One song at a time, with equal-power crossfades. Auto starts relaxed and gets more intense with every
/// area. A fixed choice plays its own day and night arrangement in sync.
/// </summary>
sealed class Soundtrack : IDisposable
{
    static readonly string[] Climb = ["boardwalk", "overdrive", "overdrive-night", "avalanche", "meltdown", "daybreak"];
    static readonly (string Name, string Day, string Night)[] Songs =
    [
        ("Auto", "", ""),
        ("Stampede", "stampede", "stampede-night"),
        ("Boardwalk", "boardwalk", "boardwalk-night"),
        ("Overdrive", "overdrive", "overdrive-night"),
        ("Original", "hop", "moonrise"),
        ("Avalanche", "avalanche", "avalanche"),
        ("Meltdown", "meltdown", "meltdown"),
        ("Daybreak", "daybreak", "daybreak")
    ];
    public int Index { get; private set; }
    public string Name => Songs[Index].Name;
    public float Volume = 1;
    Music current, previous;
    string playing = "";
    float fade = 1, length = 1, level, pitch = 1;
    bool held;

    public Soundtrack(int saved) => Index = saved >= 0 && saved < Songs.Length ? saved : 0;

    public void Next(int by = 1) => Index = (Index + by + Songs.Length) % Songs.Length;

    public static (float Outgoing, float Incoming) Gains(float fraction)
    {
        var (sin, cos) = MathF.SinCos(fraction * MathF.PI / 2);
        return (MathF.Max(0, cos), sin);
    }

    public static string Choose(int index, int biome) => index == 0 ? Climb[biome] : biome > 0 ? Songs[index].Night : Songs[index].Day;

    void Change(string name, float seconds)
    {
        bool paired = playing != "" && Songs.Any(s => (s.Day == playing && s.Night == name) || (s.Night == playing && s.Day == name));
        float at = paired && IsMusicValid(current) ? GetMusicTimePlayed(current) : 0;
        if (IsMusicValid(previous)) UnloadMusicStream(previous);
        previous = current;
        current = default;
        playing = name;
        fade = 0;
        length = seconds;
        if (!IsAudioDeviceReady()) return;
        current = LoadMusicStream($"assets/{name}.ogg");
        if (!IsMusicValid(current)) return;
        current.Looping = true;
        SetMusicVolume(current, 0);
        PlayMusicStream(current);
        if (at > 0) SeekMusicStream(current, at);
    }

    /// <param name="mood">1 in play, lower in menus. Zero winds the song down after a death.</param>
    public void Update(int biome, float mood, float speed, bool paused, float dt)
    {
        string wanted = Choose(Index, biome);
#if BROWSER
        // Most songs are still downloading when the first climb starts.
        if (wanted != playing && !File.Exists($"assets/{wanted}.ogg")) wanted = playing == "" ? "boardwalk" : playing;
#endif
        if (wanted != playing) Change(wanted, playing == "" ? .6f : biome > 0 ? 3 : 1.2f);
        if (paused != held)
        {
            held = paused;
            foreach (var song in new[] { current, previous })
                if (IsMusicValid(song)) { if (paused) PauseMusicStream(song); else ResumeMusicStream(song); }
        }
        if (paused) return;
        fade = Math.Min(1, fade + dt / length);
        level += (mood * .2f * Volume - level) * (1 - MathF.Exp(-6 * dt));
        pitch += (speed - pitch) * (1 - MathF.Exp(-3.5f * dt));
        var (old, now) = Gains(fade);
        Feed(current, level * now);
        Feed(previous, level * old);
        if (fade < 1 || !IsMusicValid(previous)) return;
        UnloadMusicStream(previous);
        previous = default;
    }

    void Feed(Music song, float gain)
    {
        if (!IsMusicValid(song)) return;
        SetMusicVolume(song, gain);
        SetMusicPitch(song, pitch);
        UpdateMusicStream(song);
    }

    public void Dispose()
    {
        if (IsMusicValid(current)) UnloadMusicStream(current);
        if (IsMusicValid(previous)) UnloadMusicStream(previous);
    }
}
