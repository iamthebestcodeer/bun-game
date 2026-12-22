using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

/// <summary>Sound effects with several voices each, so quick repeats overlap instead of cutting off.</summary>
sealed class Audio : IDisposable
{
    const int Voices = 5;
    static readonly string[] Names =
    [
        "jump", "land", "break", "crack", "spring", "carrot", "gold", "bubble", "rocket", "freeze", "magnet", "pop", "hit", "smash",
        "lash", "shatter", "warn", "strike", "beaten", "biome", "flow", "flowlost", "surge", "close", "death", "result", "best", "surface",
        "tick", "ok", "back", "buy", "deny", "feat"
    ];
    readonly Dictionary<string, (Sound[] Voices, int[] Next)> bank = [];
    readonly Music lava;
    readonly Random random = new();
    float lavaLevel, sinceCarrot = 9;
    int carrots;
    public float Volume = 1;

    public Audio()
    {
        if (!IsAudioDeviceReady()) return;
        foreach (string name in Names)
        {
            var first = LoadSound($"assets/sfx/{name}.ogg");
            var voices = new Sound[Voices];
            voices[0] = first;
            for (int i = 1; i < Voices; i++) voices[i] = LoadSoundAlias(first);
            bank[name] = (voices, [0]);
        }
        lava = LoadMusicStream("assets/sfx/lava.ogg");
        lava.Looping = true;
        SetMusicVolume(lava, 0);
        PlayMusicStream(lava);
    }

    public void Play(string name, float volume = 1, float pitch = 1, float x = 160)
    {
        if (Volume <= 0 || !bank.TryGetValue(name, out var set)) return;
        var voice = set.Voices[set.Next[0]++ % Voices];
        SetSoundVolume(voice, Math.Clamp(volume * Volume, 0, 1));
        SetSoundPitch(voice, pitch);
        SetSoundPan(voice, Math.Clamp(.5f - (x - 160) / 700, .2f, .8f));
        PlaySound(voice);
    }

    public void React(Happening h, Climb g)
    {
        float x = h.At.X, near = Math.Clamp(1.15f - MathF.Abs(h.At.Y - g.S.Feet.Y) / 420, 0, 1), loose = .95f + random.NextSingle() * .1f;
        switch (h.Kind)
        {
            // The hop climbs a scale with your flow, so a good run sounds like one.
            case Ev.Jump: Play("jump", .5f, (1 + Math.Min(g.S.Flow, 50) * .008f) * loose, x); break;
            case Ev.Reach: Play("jump", .7f, 1.35f, x); break;
            case Ev.Clutch: Play("close", .7f, 1.1f, x); break;
            case Ev.Land: Play("land", .6f, (h.Value == (int)Kind.Brittle ? 1.3f : 1) * loose, x); break;
            case Ev.Break: Play("break", .45f * near, loose, x); break;
            case Ev.Spring: Play("spring", .8f, loose, x); break;
            case Ev.Carrot:
                carrots = sinceCarrot < 1.6f ? Math.Min(carrots + 1, 12) : 0;
                sinceCarrot = 0;
                Play("carrot", .7f, MathF.Pow(2, carrots / 12f), x);
                break;
            case Ev.Gold: Play("gold", .8f, 1, x); break;
            case Ev.Power: Play((Item)h.Value switch { Item.Bubble => "bubble", Item.Rocket => "rocket", Item.Frost => "freeze", _ => "magnet" }, .9f); break;
            case Ev.Hit: Play("hit", 1, loose, x); break;
            case Ev.Pop: Play("pop", 1, 1, x); break;
            case Ev.Smash: Play("smash", .85f, MathF.Pow(2, Math.Min(g.S.SmashChain, 12) / 12f), x); break;
            case Ev.Lash: Play("lash", .7f * near, loose, x); break;
            case Ev.Crack: Play("crack", .8f * near, loose, x); break;
            case Ev.Shatter: Play("shatter", .8f * near, loose, x); break;
            case Ev.Warn: Play("warn", .8f, loose, x); break;
            case Ev.Strike: Play("strike", 1, loose, x); break;
            case Ev.Beaten: Play("beaten"); break;
            case Ev.Biome: Play("biome", .9f); break;
            case Ev.Flow: Play("flow", .8f, 1 + (h.Value - 2) * .12f); break;
            case Ev.FlowLost: Play("flowlost", .6f); break;
            case Ev.Surge: Play("surge"); break;
            case Ev.Close: Play("close", .7f, 1, x); break;
            case Ev.Death: Play("death"); break;
            case Ev.Surface: Play("surface"); break;
        }
    }

    public void Update(Climb g, bool playing, float dt)
    {
        sinceCarrot += dt;
        if (!IsMusicValid(lava)) return;
        float near = playing && !g.Frozen ? Math.Clamp(1 - (g.S.Lava - g.S.Feet.Y - 40) / 330, 0, 1) : 0;
        lavaLevel += (near * near * .75f * Volume - lavaLevel) * (1 - MathF.Exp(-5 * dt));
        SetMusicVolume(lava, lavaLevel);
        UpdateMusicStream(lava);
    }

    public void Dispose()
    {
        foreach (var (voices, _) in bank.Values)
        {
            for (int i = 1; i < Voices; i++) UnloadSoundAlias(voices[i]);
            UnloadSound(voices[0]);
        }
        if (IsMusicValid(lava)) UnloadMusicStream(lava);
    }
}
