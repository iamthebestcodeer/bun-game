using System.Numerics;
using static System.MathF;

enum Phase { Title, Drop, Ready, Jump, Fall, Splash, Result }
[Flags] enum Lane { None, Left, Right, Both = Left | Right }
enum Cue { Land, Jump, Hit, Ghost, End }

sealed partial class Climb(int seed, Action<Cue> play)
{
    public const int LeftEdge = 42, RightEdge = 191, LedgeWidth = 87;
    public const float Step = 95, Ground = 370, Tick = 1f / 120;
    // Each digit is a bit mask of the ledges present on one floor.
    const string Opening = "3112221211211113113221323112212112312";
    // Beginners have 1.5 seconds. Past the caves the window narrows to 350 ms.
    public static int Lifetime(int row) => Math.Max(42, 180 - Math.Clamp(row - 5, 0, 35) * 3 - Math.Max(0, row - 40) / 2);
    public static float LavaSpeed(int height) => Math.Min(245, 80 + height * 1.85f);
    readonly Dictionary<(int Row, Lane Side), int> expiry = [];
    readonly List<(int Row, Lane Side)> touched = new(8);
    int ticks;
    readonly Random random = new(seed);
    public readonly List<(int Row, Lane Side, float Time)> Breaks = new(4);
    public readonly Dictionary<int, Lane> Floors = [];
    public readonly Dictionary<int, float> Enemies = [];
    public readonly List<(Vector2 Position, Vector2 Speed, float Life, bool Magic)> Sparks = [];
    public Phase State { get; private set; } = Phase.Title;
    public int Highest { get; private set; }
    public int Row { get; private set; }
    public int Score => Highest * 2;
    public Lane Side { get; private set; }
    public Vector2 Feet { get; private set; }
    public Vector2 Origin { get; private set; }
    public float Time { get; private set; }
    public float Age { get; private set; }
    public float Camera { get; private set; }
    public float Lava { get; private set; }
    public float Immunity { get; private set; }
    public bool Straight => Origin.X == target.X;
    public float Progress => Min(Age / duration, 1);
    Vector2 target;
    Lane queued;
    float duration, speed;

    public void Start()
    {
        ticks = 0;
        expiry.Clear();
        touched.Clear();
        Breaks.Clear();
        Floors.Clear();
        Enemies.Clear();
        Sparks.Clear();
        Highest = Row = 0;
        Side = Lane.Left;
        queued = Lane.None;
        Camera = Time = Immunity = 0;
        Lava = 500;
        Feet = new(80, -40);
        for (int i = 0; i <= 10; i++) Generate(i);
        Set(Phase.Drop);
    }

    void Generate(int i)
    {
        Floors[i] = i < Opening.Length ? (Lane)(Opening[i] - '0')
            : random.NextSingle() < .08f ? Lane.Both : (Lane)random.Next(1, 3);
        if (i == 10 || (i is >= 15 and < 31 && Floors[i] == Lane.Both)
            || (i is >= 31 and < 70 && i % 3 == 1) || (i >= 70 && i % 2 == 0))
        {
            Floors[i] = Lane.Both;
            Enemies[i] = random.NextSingle() * Tau;
        }
        Floors.Remove(i - 24);
        Enemies.Remove(i - 24);
    }

    void Set(Phase next)
    {
        State = next;
        Age = 0;
    }

    public void Move(Lane lane)
    {
        if (State == Phase.Ready || (State == Phase.Jump && Progress > .53f)
            || (State == Phase.Drop && Age > .22f)) queued = lane;
    }

    public void Drop()
    {
        if (State == Phase.Ready && Row > 0) Fall(360);
    }

    void Fall(float velocity)
    {
        speed = velocity;
        queued = Lane.None;
        Feet += Vector2.UnitY;
        Set(Phase.Fall);
    }

    public Vector2 Arc(float t) => Vector2.Lerp(Origin, target, 1 - Pow(1 - t, 1.55f))
        - new Vector2(0, 280 * t * (1 - t));

    public Vector2 Enemy(int i)
    {
        float a = Time * EnemySpeed(i) + Enemies[i];
        return new(160 + 87 * Sin(a), Ground - i * Step - 25 + Sin(3 * a) * 6);
    }

    public static float EnemySpeed(int row) => Math.Min(3.6f, 2.1f + row * .014f);

    public float Remaining(int row, Lane side) =>
        expiry.TryGetValue((row, side), out int end) ? (end - ticks) / (float)Lifetime(row) : 1;

    void ExpireLedges()
    {
        ticks++;
        for (int j = touched.Count - 1; j >= 0; j--)
        {
            var key = touched[j];
            if (expiry[key] > ticks) continue;
            touched.RemoveAt(j);
            expiry.Remove(key);
            if (!Floors.TryGetValue(key.Row, out var mask)) continue;
            Floors[key.Row] = mask & ~key.Side;
            Breaks.Add((key.Row, key.Side, Time));
            if (State == Phase.Ready && Row == key.Row && Side == key.Side)
                Fall(0);
        }
    }

    // A hit cancels the arc before the rabbit reaches its intended lane.
    // Test the feet against the same world bounds used for drawing.
    bool TryLand(int row)
    {
        float x = Feet.X;
        if (x < LeftEdge || x > RightEdge + LedgeWidth) return false;
        if (row != 0 && x > LeftEdge + LedgeWidth && x < RightEdge) return false;
        Lane support = x < 160 ? Lane.Left : Lane.Right;
        if ((Floors.GetValueOrDefault(row) & support) == 0) return false;
        Side = support;
        Land(row);
        return true;
    }

    void Land(int i)
    {
        if (i > 0 && expiry.TryAdd((i, Side), ticks + Lifetime(i)))
            touched.Add((i, Side));
        Row = i;
        Feet = new(Feet.X, Ground - Row * Step);
        if (Row > Highest)
        {
            Highest = Row;
            Generate(Highest + 10);
            if (Highest == 36) play(Cue.Ghost);
        }
        Set(Phase.Ready);
    }

    void Burst(Vector2 at, int count, bool magic = false)
    {
        for (int j = 0; j < count; j++)
            Sparks.Add((at, new(random.Next(-115, 116), random.Next(-180, -45)), .14f + random.NextSingle() * .22f, magic));
    }

    public void Update()
    {
        Age += Tick;
        Time += Tick;
        if (State is Phase.Title or Phase.Result) return;
        for (int j = Breaks.Count - 1; j >= 0; j--)
            if (Time - Breaks[j].Time > .42f) Breaks.RemoveAt(j);
        for (int j = Sparks.Count - 1; j >= 0; j--)
        {
            var p = Sparks[j];
            p.Position += p.Speed * Tick;
            p.Speed.Y += 690 * Tick;
            p.Life -= Tick;
            if (p.Life <= 0) Sparks.RemoveAt(j);
            else Sparks[j] = p;
        }
        if (State == Phase.Splash)
        {
            if (Age > .56f) { Set(Phase.Result); play(Cue.End); }
            return;
        }
        ExpireLedges();
        Immunity -= Tick;
        switch (State)
        {
            case Phase.Drop:
                Feet = new(80, -40 + 410 * Min(1, Pow(Age / .36f, 2)));
                if (Age >= .36f) { play(Cue.Land); Burst(Feet, 8); Land(0); }
                break;
            case Phase.Ready when queued != Lane.None && Age >= .048f:
                Origin = Feet;
                Side = queued;
                queued = Lane.None;
                target = new(Side == Lane.Left ? 80 : 240, Ground - (Row + 1) * Step);
                duration = Straight ? .235f : .31f;
                Set(Phase.Jump);
                Burst(Feet, 5);
                play(Cue.Jump);
                break;
            case Phase.Jump:
                Feet = Arc(Progress);
                if (Progress >= 1 && !TryLand(Row + 1)) Fall(200);
                break;
            case Phase.Fall:
                float old = Feet.Y;
                speed = Min(1050, speed + 2200 * Tick);
                Feet += new Vector2(0, speed * Tick);
                int i = (int)Ceiling((Ground - Feet.Y) / Step);
                if (Ground - i * Step >= old) TryLand(i);
                break;
        }
        if (Highest > 0)
        {
            float clearance = Max(165, 350 - Highest * 1.65f);
            Lava = Min(Lava - Tick * LavaSpeed(Highest), Ground - Highest * Step + clearance);
            float goal = Max(Ground - Highest * Step - 300, Feet.Y - 386);
            Camera += (goal - Camera) * (1 - Exp(-12 * Tick));
        }
        if (Immunity <= 0)
        {
            foreach (int floor in Enemies.Keys)
            {
                if (MathF.Abs(Ground - floor * Step - Feet.Y - 15) > 28) continue;
                Vector2 enemy = Enemy(floor);
                if (Vector2.Distance(enemy, Feet - new Vector2(0, 10)) >= 21) continue;
                Burst(enemy, 18, true);
                Enemies.Remove(floor);
                Immunity = .85f;
                Fall(290);
                play(Cue.Hit);
                break;
            }
        }
        if (Feet.Y >= Lava)
        {
            Burst(Feet, 28);
            play(Cue.Hit);
            Set(Phase.Splash);
        }
    }
}
