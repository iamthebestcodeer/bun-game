using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

/// <summary>A fixed pool of particles. Nothing is allocated while playing.</summary>
sealed class Sparks(Kit kit)
{
    struct Spark
    {
        public Kit.Sprite Sprite;
        public Vector2 At, Speed;
        public float Life, Span, Size, Grow, Turn, Spin, Gravity, Drag, Stretch;
        public Color Color;
        public bool Light, Flip;
    }
    readonly Spark[] pool = new Spark[700];
    readonly Kit.Sprite ring = kit["ring"], smoke = kit["smoke"];
    int count;
    Random random = new();
    public void Seed(int seed) => random = new(seed);

    float R(float a, float b) => a + (b - a) * random.NextSingle();
    public void Clear() => count = 0;

    public void Add(Kit.Sprite sprite, Vector2 at, Vector2 speed, float life, float size, Color color, bool light = false,
        float gravity = 0, float drag = 0, float spin = 0, float grow = 0, float turn = 0, float stretch = 0, bool flip = false)
    {
        if (count == pool.Length) return;
        pool[count++] = new Spark
        {
            Sprite = sprite, At = at, Speed = speed, Life = life, Span = life, Size = size, Color = color, Light = light,
            Gravity = gravity, Drag = drag, Spin = spin, Grow = grow, Turn = turn, Stretch = stretch, Flip = flip
        };
    }

    public void Burst(string name, Vector2 at, int amount, float power, float life, float size, Color color, bool light = false, float gravity = 500, float up = .4f)
    {
        var s = kit[name];
        for (int i = 0; i < amount; i++)
        {
            float a = R(0, MathF.Tau), v = power * R(.25f, 1);
            Add(s, at + new Vector2(R(-4, 4), R(-3, 3)), new(MathF.Cos(a) * v, MathF.Sin(a) * v - power * up), life * R(.5f, 1), size * R(.55f, 1.2f), color,
                light, gravity, 1.6f, R(-500, 500), -size * .5f / life, R(0, 360));
        }
    }

    public void Ring(Vector2 at, float from, float to, float life, Color color) =>
        Add(ring, at, default, life, from / 16, color, true, grow: (to - from) / 16 / life);

    public void Puff(Vector2 at, int amount, float spread, Color color)
    {
        for (int i = 0; i < amount; i++)
        {
            float d = R(-1, 1);
            Add(smoke, at + new Vector2(d * 8, -2), new(d * spread, R(-34, -4)), R(.25f, .5f), R(.22f, .42f), color, drag: 3, spin: R(-90, 90), grow: .7f, turn: R(0, 360));
        }
    }

    /// <summary>Break a drawn sprite into the pieces it was made of.</summary>
    public void Shatter(string name, Vector2 topLeft, int pieces, bool flip, Vector2 push)
    {
        for (int i = 0; i < pieces; i++)
        {
            var s = kit.Slice(name, i, pieces);
            float x = (flip ? pieces - 1 - i : i) * s.W + s.W / 2;
            Add(s, topLeft + new Vector2(x, s.H / 2), new(R(-40, 40) + (x - pieces * s.W / 2) * .9f + push.X, R(-90, 10) + push.Y), R(.6f, .95f), 1, Color.White,
                gravity: 900, spin: R(-260, 260), flip: flip);
        }
    }

    public void Update(float dt)
    {
        for (int i = count - 1; i >= 0; i--)
        {
            ref var p = ref pool[i];
            p.Life -= dt;
            if (p.Life <= 0) { pool[i] = pool[--count]; continue; }
            p.Speed.Y += p.Gravity * dt;
            p.Speed *= MathF.Exp(-p.Drag * dt);
            p.At += p.Speed * dt;
            p.Turn += p.Spin * dt;
            p.Size = Math.Max(.01f, p.Size + p.Grow * dt);
        }
    }

    public void Draw(bool light)
    {
        for (int i = 0; i < count; i++)
        {
            ref var p = ref pool[i];
            if (p.Light != light) continue;
            float t = p.Life / p.Span;
            var scale = new Vector2(p.Flip ? -p.Size : p.Size, p.Size);
            float turn = p.Turn;
            if (p.Stretch > 0)
            {
                // Streaks point along their own movement.
                scale = new(p.Size * (1 + p.Speed.Length() * p.Stretch), p.Size * .5f);
                turn = MathF.Atan2(p.Speed.Y, p.Speed.X) * 180 / MathF.PI;
            }
            kit.Draw(p.Sprite, p.At, new(.5f), scale, turn, Fade(p.Color, p.Color.A / 255f * Math.Min(1, t * 2.2f)));
        }
    }
}
