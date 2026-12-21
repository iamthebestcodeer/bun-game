using Raylib_cs;
using static Raylib_cs.Raylib;

sealed class Soundtrack : IDisposable
{
    static readonly (string Name, string Day, string Night)[] Songs =
    [
        ("Auto", "boardwalk", "overdrive"),
        ("Stampede", "stampede", "stampede-night"),
        ("Boardwalk", "boardwalk", "boardwalk-night"),
        ("Overdrive", "overdrive", "overdrive-night"),
        ("Original", "hop", "moonrise")
    ];
    public int Index { get; private set; }
    public string Name => Index == 0 ? (late ? "Auto - Overdrive" : "Auto - Boardwalk") : Songs[Index].Name;
    bool late;
    float volume, progress = 1, duration;
    Band current;
    Band? previous;

    public Soundtrack(int saved)
    {
        Index = saved >= 0 && saved < Songs.Length ? saved : 0;
        current = new Band(Index, false);
    }

    public void Next()
    {
        Index = (Index + 1) % Songs.Length;
        Change(.8f);
    }

    void Change(float seconds)
    {
        previous?.Dispose();
        previous = current;
        current = new Band(Index, late);
        progress = 0;
        duration = seconds;
    }

    public static (float Outgoing, float Incoming) Gains(float fraction)
    {
        var angle = fraction * MathF.PI / 2;
        return (MathF.Max(0, MathF.Cos(angle)), MathF.Sin(angle));
    }

    public void Update(Climb game, bool paused, bool muted, float dt)
    {
        bool night = game.Highest >= 32;
        if (night != late)
        {
            late = night;
            if (Index == 0) Change(late ? 3f : 1.5f);
        }
        float level = game.State switch
        {
            Phase.Title => .12f,
            Phase.Splash or Phase.Result => .065f,
            _ => .155f
        };
        volume = muted ? 0 : volume + (level - volume) * (1 - MathF.Exp(-6 * dt));
        if (previous != null && !paused) progress = Math.Min(1, progress + dt / duration);
        var gains = Gains(progress);
        float violet = Math.Clamp((game.Highest - 30) / 6f, 0, 1);
        current.Update(volume * gains.Incoming, violet, paused, dt);
        if (previous == null) return;
        previous.Update(volume * gains.Outgoing, violet, paused, dt);
        if (progress >= 1)
        {
            previous.Dispose();
            previous = null;
        }
    }

    // Auto streams only one song outside a transition. Manual presets keep
    // their synchronized day and night arrangements running together.
    sealed class Band : IDisposable
    {
        readonly Music day, night;
        bool suspended;
        float mix;

        public Band(int index, bool late)
        {
            day = Start(index == 0 && late ? Songs[index].Night : Songs[index].Day);
            if (index != 0) night = Start(Songs[index].Night);
            mix = late ? 1 : 0;
        }

        static Music Start(string name)
        {
            if (!IsAudioDeviceReady()) return default;
            var track = LoadMusicStream($"assets/{name}.ogg");
            if (IsMusicValid(track))
            {
                track.Looping = true;
                SetMusicVolume(track, 0);
                PlayMusicStream(track);
            }
            return track;
        }

        public void Update(float level, float violet, bool paused, float dt)
        {
            if (!paused) mix += (violet - mix) * (1 - MathF.Exp(-3 * dt));
            float blend = IsMusicValid(night) ? mix : 0;
            UpdateTrack(day, level * (1 - blend), paused);
            UpdateTrack(night, level * blend, paused);
            suspended = paused;
        }

        void UpdateTrack(Music track, float gain, bool paused)
        {
            if (!IsMusicValid(track)) return;
            SetMusicVolume(track, gain);
            if (paused && !suspended) PauseMusicStream(track);
            if (!paused && suspended) ResumeMusicStream(track);
            if (!paused) UpdateMusicStream(track);
        }

        public void Dispose()
        {
            if (IsMusicValid(day)) UnloadMusicStream(day);
            if (IsMusicValid(night)) UnloadMusicStream(night);
        }
    }

    public void Dispose()
    {
        current.Dispose();
        previous?.Dispose();
    }
}
