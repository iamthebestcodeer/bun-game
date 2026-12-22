using System.Numerics;
using static System.MathF;

enum Ev
{
    Jump, Land, Break, Spring, Carrot, Gold, Power, Hit, Pop, Smash, Trap, Lash, Crack, Drop, Shatter,
    Warn, Strike, Beaten, Biome, Flow, FlowLost, Surge, Close, Thud, Death, Over, Surface, Reach, Clutch
}
readonly record struct Happening(Ev Kind, Vector2 At, int Value = 0);

/// <summary>
/// The rules of the climb at a fixed 120 Hz. Nothing here draws, plays audio or reads a clock,
/// so tests and bots run exactly the game that players do.
/// </summary>
sealed class Climb(Action<Happening>? tell = null)
{
    public const float LeftEdge = 42, RightEdge = 191, LedgeWidth = 87, LeftX = 80, RightX = 240;
    public const float Step = 95, Ground = 370, Tick = 1f / 120, FlowWindow = 1.5f;
    public RunState S { get; private set; } = new();
    public Course Map => Courses.All[S.Map];
    public float Time => S.Ticks * Tick;
    public bool InRun => S.Floors.Count > 0 && S.Phase is not (Phase.Splash or Phase.Over);
    public float Progress => Min(S.Age / S.Duration, 1);
    public bool Frozen => S.Ticks < S.FrostEnd;
    public bool Surging => S.Ticks < S.SurgeEnd;
    public int Multiplier => S.Flow >= 50 ? 4 : S.Flow >= 25 ? 3 : S.Flow >= 10 ? 2 : 1;

    static int Seconds(float s) => (int)(s * 120);
    public static float RowY(int row) => Ground - row * Step;
    public static float LaneX(Lane lane) => lane == Lane.Left ? LeftX : RightX;
    static Lane Other(Lane lane) => lane ^ Lane.Both;
    static float Frac(float v) => v - Floor(v);
    static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }

    // Eases off slowly and levels out, so the late floors ask for skill and never for reflexes nobody has.
    public static int Lifetime(int row) => (int)(72 + 118 * Exp(-Max(0, row - 5) / 85f));

    /// <summary>
    /// A ledge always outlasts the wait it asks for. When the next floor has to be timed, the ledge
    /// below it holds long enough to watch one full opening go by.
    /// </summary>
    public int Life(Floor f, Lane side)
    {
        int life = (int)(Lifetime(Map.Pace(f.Row)) * Map.Life);
        if (f.Kind(side) == Kind.Brittle || f.Was(side) == Kind.Brittle) life = Math.Max(48, life / 2);
        if (S.At(f.Row + 1) is not { } next) return life;
        int wait = next.Foe is Foe.Wheel or Foe.Toad or Foe.Ghost or Foe.Spider or Foe.Bat ? 108
            : Map.InLair(f.Row) ? 112 : 0;
        if (next.Left is Kind.Glider || next.Right is Kind.Glider) wait = 170;
        else if (next.Left is Kind.Phase || next.Right is Kind.Phase) wait = Math.Max(wait, 116);
        return Math.Max(life, wait);
    }
    public static float LavaSpeed(int row) => 36 + 104 * (1 - Exp(-row / 75f));
    /// <summary>How hard the lava is pushing on a map where it comes in waves. It evens out to 1.</summary>
    public float Wave => 1 + .85f * Sin(Time * Tau / 6);
    public static float Clearance(int row) => Max(250, 460 - row * 1.2f);

    void Tell(Ev kind, Vector2 at, int value = 0) => tell?.Invoke(new(kind, at, value));

    public void Start(uint seed, int[]? perks = null, bool daily = false, int map = 0)
    {
        S = new RunState { Rng = seed | 1, Daily = daily, Map = map, Feet = new(LeftX, -40), Lava = 520, Perks = [.. perks ?? new int[4]] };
        S.Shield = S.Perks[0] >= 3;
        Tower.Extend(S);
        Set(Phase.Drop);
    }

    /// <summary>Jump to a later floor. Used by the automated captures and tests.</summary>
    public void Warp(int row)
    {
        S.Floors.Clear();
        S.Highest = S.Row = Math.Max(0, row - 1);
        S.Floors.Add(new Floor { Row = S.Row, Left = Kind.Solid, Right = Kind.Solid });
        Tower.Extend(S);
        S.Feet = new(LeftX, RowY(S.Row));
        S.Camera = S.Feet.Y - 386;
        S.Lava = RowY(S.Highest) + Clearance(S.Highest);
        S.LastLand = S.Ticks;
        Set(Phase.Ready);
    }

    public bool Restore(RunState? saved)
    {
        if (saved == null || !saved.Valid()) return false;
        S = saved.Clone();
        return true;
    }

    /// <summary>Used by the bots to try out a move without affecting the real run.</summary>
    public static Climb Imagine(RunState from) => new() { S = from.Clone() };

    void Set(Phase next) { S.Phase = next; S.Age = 0; }

    // ----- Where moving things are -----

    float Cycle(Floor f, float period) => Frac((Time + f.Offset) / period);

    public float GliderX(Floor f)
    {
        float p = Cycle(f, 2.8f);
        return LeftX + (RightX - LeftX) * Smooth((p < .5f ? p * 2 : 2 - 2 * p) * 1.9f - .45f);
    }

    /// <summary>1 is solid. Below 1 the ledge is flickering out or gone.</summary>
    public float Presence(Floor f)
    {
        float p = Cycle(f, 2.4f);
        return p < .5f ? 1 : p < .64f ? 1 - (p - .5f) / .14f * .5f : p < .9f ? 0 : (p - .9f) * 5;
    }
    bool PhasedOut(Floor f) => Cycle(f, 2.4f) is >= .64f and < .94f;

    /// <summary>0 hidden, up to .35 is the warning, 1 is fully out.</summary>
    public float SpikeHeight(Floor f)
    {
        float p = Cycle(f, 2.1f);
        return p < .55f ? 0 : p < .72f ? .35f * Smooth((p - .55f) * 12) : p < .76f ? .35f + (p - .72f) * 16.25f : p < .94f ? 1 : (1 - p) / .06f;
    }

    public Vector2 BatAt(Floor f, float time)
    {
        float a = time * Min(3.4f, 2 + f.Row * .009f) + f.Offset;
        return new(160 + 87 * Sin(a), RowY(f.Row) - 25 + Sin(3 * a) * 6);
    }

    public (Vector2 At, float Solid) GhostAt(Floor f)
    {
        float p = Cycle(f, 2.6f) * 2, q = Frac(p);
        float solid = Smooth(Min(q * 4, (1 - q) * 5));
        return (new(p < 1 ? LeftX : RightX, RowY(f.Row) - 24 + Sin(Time * 3 + f.Row) * 3), solid);
    }

    public Vector2 SpiderAt(Floor f)
    {
        float p = Cycle(f, 2.5f);
        float down = p < .38f ? 0 : p < .52f ? Smooth((p - .38f) / .14f) : p < .76f ? 1 : 1 - Smooth((p - .76f) / .24f);
        return new(160 + Sin(Time * 2 + f.Row) * 2, RowY(f.Row) - 80 + 56 * down);
    }

    /// <summary>Reach is the tongue's length from 0 to 1. Puff is the inflated warning just before it.</summary>
    public (float Reach, float Puff) Toad(Floor f)
    {
        float p = Cycle(f, 2.6f);
        float reach = p < .7f ? 0 : p < .75f ? (p - .7f) * 20 : p < .84f ? 1 : Max(0, 1 - (p - .84f) * 14);
        return (reach, p is > .48f and < .7f ? Smooth((p - .48f) / .2f) : 0);
    }

    public Vector2 IcicleAt(Floor f)
    {
        float t = f.Trigger == 0 ? 0 : Max(0, (S.Ticks - f.Trigger) * Tick - .6f);
        return new(LaneX(f.FoeSide), RowY(f.Row) - 70 + 720 * t * t);
    }

    public Vector2 WheelAt(Floor f, int ball)
    {
        float a = (Time * 2.5f + f.Offset) * (f.Row % 2 == 0 ? 1 : -1);
        return new Vector2(160, RowY(f.Row) - 36) + new Vector2(Cos(a), Sin(a)) * (18 * ball);
    }

    // ----- Input -----

    public void Move(Lane lane)
    {
        if (S.Phase == Phase.Fall)
        {
            if (CanClutch(lane)) Clutch(lane);
            else
            {
                // Grabbing at nothing uses up the try, so it takes a look and not a mash.
                S.Drift = lane;
                S.Clutched = true;
            }
            return;
        }
        if (S.Phase == Phase.Jump && S.TargetRow > S.Row + 1)
        {
            // You can steer a spring launch until just before it lands.
            if (Progress < .9f) { S.Side = lane; S.Target.X = LaneX(lane); }
            return;
        }
        if (S.Phase == Phase.Ready || (S.Phase == Phase.Jump && Progress > .35f) || (S.Phase == Phase.Drop && S.Age > .2f)
            || (S.Phase == Phase.Rocket && S.Feet.Y < RowY(S.TargetRow) + 60)) S.Queued = lane;
    }

    public void MoveUp()
    {
        var near = S.Feet.X < 160 ? Lane.Left : Lane.Right;
        Move(S.Phase == Phase.Fall && !CanClutch(near) && CanClutch(Other(near)) ? Other(near) : near);
    }

    /// <summary>The floor a falling rabbit has just slipped past, which is the one it can still grab.</summary>
    int Slipped => (int)Ceiling((Ground - S.Feet.Y) / Step);

    const float Grasp = 60; // How far below a ledge the rabbit can still reach it.

    /// <summary>One quick press can save each fall, if there is a ledge on that side to grab.</summary>
    public bool CanClutch(Lane lane) =>
        S.Phase == Phase.Fall && !S.Clutched && Slipped > 0 && S.Feet.Y - RowY(Slipped) <= Grasp && S.At(Slipped) is { } f && Holds(f, lane);

    void Clutch(Lane lane)
    {
        int row = Slipped;
        S.Row = S.At(row - 1) != null ? row - 1 : row;
        Leap(lane, row, .26f);
        S.Clutching = S.Clutched = true;
        Tell(Ev.Reach, S.Feet);
    }

    public void Drop()
    {
        if (S.Phase == Phase.Ready && S.Row > 0) Fall(360);
    }

    // ----- Rules -----

    void Fall(float velocity)
    {
        S.Speed = velocity;
        S.Queued = S.Drift = Lane.None;
        S.Clutching = false;
        S.Feet.Y += 1;
        Set(Phase.Fall);
    }

    public bool Holds(Floor f, Lane side) => f.Kind(side) switch
    {
        Kind.None => false,
        Kind.Phase => !PhasedOut(f),
        _ => true
    };

    Lane Support(int row)
    {
        float x = S.Feet.X;
        if (S.At(row) is not { } f) return Lane.None;
        if (row == 0) return x is < LeftEdge or > RightEdge + LedgeWidth ? Lane.None : x < 160 ? Lane.Left : Lane.Right;
        foreach (Lane side in (ReadOnlySpan<Lane>)[Lane.Left, Lane.Right])
        {
            if (!Holds(f, side)) continue;
            float middle = f.Kind(side) == Kind.Glider ? GliderX(f) : side == Lane.Left ? LeftEdge + LedgeWidth / 2 : RightEdge + LedgeWidth / 2;
            if (Abs(x - middle) <= LedgeWidth / 2 + 3) return side;
        }
        return Lane.None;
    }

    bool TryLand(int row)
    {
        var side = Support(row);
        if (side == Lane.None) return false;
        Land(row, side);
        return true;
    }

    void Land(int row, Lane side)
    {
        var f = S.At(row)!;
        var kind = f.Kind(side);
        S.Row = row;
        S.Side = S.Feet.X < 160 ? Lane.Left : Lane.Right;
        S.Feet.Y = RowY(row);
        Set(Phase.Ready);
        bool saved = S.Clutching;
        S.Clutching = S.Clutched = false;
        Reach(row);
        if (kind == Kind.Thorn && !Immune)
        {
            if (S.Shield) f.SetKind(side, Kind.Solid);
            Hurt(S.Feet - new Vector2(0, 6));
            if (S.Phase == Phase.Fall) return;
        }
        if (row > 0 && f.End(side) == 0) f.SetEnd(side, S.Ticks + Life(f, side));
        Tell(Ev.Land, S.Feet, (int)kind);
        if (saved) Tell(Ev.Clutch, S.Feet);
        if (kind == Kind.Spring && S.At(row + 3) != null)
        {
            S.Springs++;
            Leap(S.Queued == Lane.None ? S.Side : S.Queued, row + 3, .66f);
            Tell(Ev.Spring, S.Feet);
        }
    }

    /// <summary>Count every new floor once, however the rabbit got there.</summary>
    void Reach(int row)
    {
        if (row <= S.Highest) return;
        bool quick = (S.Ticks - S.LastLand) * Tick <= FlowWindow || S.Phase == Phase.Rocket;
        for (int r = S.Highest + 1; r <= row; r++)
        {
            S.Highest = r;
            int old = Multiplier;
            S.Flow = quick ? S.Flow + 1 : 1;
            S.BestFlow = Math.Max(S.BestFlow, S.Flow);
            if (Multiplier > old) Tell(Ev.Flow, S.Feet, Multiplier);
            if (r == Tower.Surface) Tell(Ev.Surface, S.Feet);
            if (r == Map.Zones[Map.ZoneAt(r)].Start) Tell(Ev.Biome, S.Feet, Map.ZoneAt(r));
            if (Map.SurgeAt(r)) { S.SurgeEnd = S.Ticks + Seconds(5); Tell(Ev.Surge, S.Feet); }
        }
        S.LastLand = S.Ticks;
        Tower.Extend(S);
    }

    void Leap(Lane side, int row, float duration)
    {
        S.Origin = S.Feet;
        S.Side = side;
        S.Queued = Lane.None;
        S.TargetRow = row;
        S.Target = new(LaneX(side), RowY(row));
        S.Duration = duration;
        Set(Phase.Jump);
    }

    bool Immune => S.Ticks < S.ImmuneEnd || S.Phase == Phase.Rocket;

    void Hurt(Vector2 at)
    {
        S.ImmuneEnd = S.Ticks + Seconds(.9f);
        if (S.Shield)
        {
            S.Shield = false;
            Tell(Ev.Pop, at);
            return;
        }
        LoseFlow();
        Fall(290);
        Tell(Ev.Hit, at);
    }

    void LoseFlow()
    {
        if (S.Flow >= 10) Tell(Ev.FlowLost, S.Feet, S.Flow);
        S.Flow = 0;
    }

    void Launch(int rows)
    {
        S.Clutching = false;
        S.TargetRow = Math.Max(S.Row, (int)Ceiling((Ground - S.Feet.Y) / Step)) + rows;
        // Give the rocket a safe place to run out of fuel.
        int highest = S.Highest;
        S.Highest = Math.Max(highest, S.TargetRow);
        Tower.Extend(S);
        S.Highest = highest;
        var f = S.At(S.TargetRow)!;
        f.Left = f.Right = Kind.Solid;
        f.Foe = Foe.None;
        S.Queued = Lane.None;
        S.SmashChain = 0;
        Set(Phase.Rocket);
    }

    void Collect(Item item, Vector2 at)
    {
        switch (item)
        {
            case Item.Carrot or Item.Gold:
                int worth = (item == Item.Gold ? 5 : 1) * Multiplier;
                S.Carrots += worth;
                // Never further than the lava usually trails, or it would only hurry back.
                if (Map.Rule == Rule.Cool) S.Lava = Max(S.Lava, Min(S.Lava + (item == Item.Gold ? 45 : 14), RowY(S.Highest) + Clearance(S.Highest)));
                Tell(item == Item.Gold ? Ev.Gold : Ev.Carrot, at, worth);
                return;
            case Item.Bubble: S.Shield = true; break;
            case Item.Frost: S.FrostEnd = S.Ticks + Seconds(4 + S.Perks[2]); break;
            case Item.Magnet: S.MagnetEnd = S.Ticks + Seconds(8 + 2 * S.Perks[3]); break;
            case Item.Rocket: Launch(8 + 2 * S.Perks[1]); break;
        }
        Tell(Ev.Power, at, (int)item);
    }

    public Vector2 ItemAt(Floor f, Lane side) =>
        new(f.Kind(side) == Kind.Glider ? GliderX(f) : LaneX(side), RowY(f.Row) - 19 + Sin(Time * 3.2f + f.Row) * 2);

    void PickUp()
    {
        var body = S.Feet - new Vector2(0, 12);
        bool magnet = S.Ticks < S.MagnetEnd || S.Phase == Phase.Rocket;
        for (int i = 0; i < S.Floors.Count; i++)
        {
            var f = S.Floors[i];
            if (Abs(RowY(f.Row) - S.Feet.Y) > 160) continue;
            foreach (Lane side in (ReadOnlySpan<Lane>)[Lane.Left, Lane.Right])
            {
                var item = f.Item(side);
                if (item == Item.None) continue;
                var at = ItemAt(f, side);
                var gap = at - body;
                bool pulled = magnet && item is Item.Carrot or Item.Gold && magnet && Abs(gap.Y) < 115;
                if (!pulled && gap.LengthSquared() > 26 * 26) continue;
                f.SetItem(side, Item.None);
                Collect(item, at);
                if (item == Item.Rocket) return;
            }
        }
    }

    void Hazards()
    {
        var body = S.Feet - new Vector2(0, 11);
        bool smashing = S.Phase == Phase.Rocket;
        foreach (var f in S.Floors)
        {
            // Icicles wake up as the rabbit gets close, wherever it is in its jump.
            if (f.Foe == Foe.Icicle && f.Trigger == 0 && S.Highest >= f.Row - 1)
            {
                f.Trigger = S.Ticks;
                Tell(Ev.Crack, IcicleAt(f));
            }
            if (f.Foe == Foe.Icicle && f.Trigger > 0 && IcicleAt(f).Y > RowY(f.Row) + 2 * Step)
            {
                f.Foe = Foe.None;
                continue;
            }
            if (f.Foe == Foe.Toad && S.Highest >= f.Row - 3 && Toad(f).Reach > 0 && (S.Ticks - 1) * Tick is var was
                && Frac((was + f.Offset) / 2.6f) < .7f) Tell(Ev.Lash, new(LaneX(f.FoeSide), RowY(f.Row) - 18));
            if (Abs(RowY(f.Row) - S.Feet.Y) > 220) continue;
            Vector2 at = default;
            bool touch = false;
            switch (f.Foe)
            {
                case Foe.Bat:
                    at = BatAt(f, Time);
                    touch = Near(at, body, 20);
                    break;
                case Foe.Ghost:
                    (at, float solid) = GhostAt(f);
                    touch = solid > .75f && Near(at, body, 21);
                    break;
                case Foe.Spider:
                    at = SpiderAt(f);
                    touch = Near(at, body, 23);
                    break;
                case Foe.Toad:
                    at = new(LaneX(f.FoeSide), RowY(f.Row) - 15);
                    touch = Near(at, body, 25);
                    float tip = Toad(f).Reach * 178 * (f.FoeSide == Lane.Left ? 1 : -1) + at.X;
                    if (!touch && !smashing && Toad(f).Reach > .1f)
                        touch = Abs(body.Y - at.Y) < 14 && body.X > Min(at.X, tip) - 6 && body.X < Max(at.X, tip) + 6;
                    break;
                case Foe.Icicle:
                    at = IcicleAt(f);
                    touch = f.Trigger > 0 && at.Y > RowY(f.Row) - 69 && Near(at + new Vector2(0, 10), body, 18);
                    break;
                case Foe.Wheel:
                    for (int ball = 1; ball <= 3 && !touch; ball++)
                        touch = Near(at = WheelAt(f, ball), body, 17);
                    break;
            }
            if (!touch) continue;
            if (smashing)
            {
                f.Foe = Foe.None;
                S.Smashed++;
                S.SmashChain++;
                S.Carrots += 2 * Multiplier;
                Tell(Ev.Smash, at, 2 * Multiplier);
            }
            else if (!Immune)
            {
                if (f.Foe == Foe.Icicle) Tell(Ev.Shatter, at);
                if (S.Shield || f.Foe is Foe.Bat or Foe.Ghost or Foe.Icicle)
                {
                    f.Foe = Foe.None;
                    if (S.Shield) S.Smashed++;
                }
                Hurt(at);
                return;
            }
        }
        if (S.Phase == Phase.Ready && !Immune && S.At(S.Row) is { } under && under.Kind(Standing(under)) == Kind.Spikes && SpikeHeight(under) > .8f)
        {
            if (S.Shield) under.SetKind(Standing(under), Kind.Solid);
            Hurt(body);
        }
        Gulp(body);
    }

    static bool Near(Vector2 a, Vector2 b, float reach) => Vector2.DistanceSquared(a, b) < reach * reach;
    public Lane Standing(Floor f) => f.Left == Kind.Glider ? Lane.Left : f.Right == Kind.Glider ? Lane.Right : S.Feet.X < 160 ? Lane.Left : Lane.Right;

    /// <summary>How far across the shaft the serpent's head is, from 0 to 1.</summary>
    public float BiteReach()
    {
        float left = (S.BiteAt - S.Ticks) * Tick;
        return S.Bite switch
        {
            Bite.Strike => Min(1, (.42f - left) * 9),
            Bite.Retreat => Smooth(left / .34f),
            _ => 0
        };
    }

    void Gulp(Vector2 body)
    {
        bool home = Map.InLair(S.Highest);
        if (!home && S.Bite == Bite.Away)
        {
            if (S.Bites == 0) return;
            S.Bites = S.BiteAt = 0;
            S.Carrots += 25;
            Tell(Ev.Beaten, S.Feet, 25);
            return;
        }
        if (S.BiteAt == 0) S.BiteAt = S.Ticks + Seconds(.5f);
        if (S.Ticks >= S.BiteAt)
            switch (S.Bite)
            {
                case Bite.Away:
                    if (S.Phase == Phase.Rocket) break;
                    S.Bite = Bite.Warn;
                    S.Bites++;
                    S.BiteRow = S.Highest + 2;
                    S.BiteSide = Tower.Next(S) < .5f ? Lane.Left : Lane.Right;
                    S.BiteAt = S.Ticks + Seconds(S.Highest < 100 ? .85f : .7f);
                    Tell(Ev.Warn, BitePoint(0));
                    break;
                case Bite.Warn:
                    S.Bite = Bite.Strike;
                    S.BiteAt = S.Ticks + Seconds(.42f);
                    Tell(Ev.Strike, BitePoint(0));
                    break;
                case Bite.Strike:
                    S.Bite = Bite.Retreat;
                    S.BiteAt = S.Ticks + Seconds(.34f);
                    break;
                case Bite.Retreat:
                    S.Bite = Bite.Away;
                    if (Map.Rule == Rule.Snakes && !Immune)
                    {
                        S.Carrots += 2 * Multiplier;
                        Tell(Ev.Carrot, S.Feet, 2 * Multiplier);
                    }
                    S.BiteAt = S.Ticks + Seconds(.35f + Tower.Next(S) * .8f);
                    break;
            }
        float reach = BiteReach();
        if (reach < .12f || S.Bite is Bite.Away or Bite.Warn) return;
        var head = BitePoint(reach);
        bool inside = S.BiteSide == Lane.Left ? body.X < head.X + 14 : body.X > head.X - 14;
        if (!inside || Abs(body.Y - head.Y) > 24) return;
        if (S.Phase == Phase.Rocket)
        {
            S.Bite = Bite.Away;
            S.BiteAt = S.Ticks + Seconds(3);
            S.Smashed++;
            S.Carrots += 10;
            Tell(Ev.Smash, head, 10);
        }
        else if (!Immune) Hurt(body);
    }

    public Vector2 BitePoint(float reach) =>
        new(S.BiteSide == Lane.Left ? 22 + 226 * reach : 298 - 226 * reach, RowY(S.BiteRow) - 28);

    void Ledges()
    {
        foreach (var f in S.Floors)
            foreach (Lane side in (ReadOnlySpan<Lane>)[Lane.Left, Lane.Right])
            {
                int end = f.End(side);
                if (f.Back(side) > 0 && S.Ticks >= f.Back(side))
                {
                    // Broken ledges grow back, so a fall is a setback instead of a dead end.
                    f.SetKind(side, f.Was(side));
                    f.SetEnd(side, 0);
                    f.SetBack(side, Kind.None, 0);
                    continue;
                }
                if (end == 0 || S.Ticks < end || f.Kind(side) == Kind.None) continue;
                float x = f.Kind(side) == Kind.Glider ? GliderX(f) : side == Lane.Left ? LeftEdge + LedgeWidth / 2 : RightEdge + LedgeWidth / 2;
                Tell(Ev.Break, new(x, RowY(f.Row)), (int)f.Kind(side) | f.Row << 4 | (side == Lane.Right ? 1 << 30 : 0));
                f.SetBack(side, f.Kind(side), S.Ticks + Seconds(1.1f));
                f.SetKind(side, Kind.None);
                f.SetItem(side, Item.None);
            }
        if (S.Phase != Phase.Ready || S.Row == 0) return;
        var under = S.At(S.Row);
        if (under == null || !Holds(under, Standing(under))) Fall(0);
        else if (under.Kind(Standing(under)) == Kind.Glider) S.Feet.X = GliderX(under);
        else if (Map.Rule == Rule.Ice)
        {
            S.Feet.X += (S.Feet.X < 160 ? 28 : -28) * Tick;
            if (Support(S.Row) == Lane.None) Fall(0);
        }
    }

    /// <summary>How much of a touched ledge's life is left, from 1 to 0.</summary>
    public float Remaining(Floor f, Lane side) =>
        f.End(side) == 0 ? 1 : (f.End(side) - S.Ticks) / (float)Life(f, side);

    public void Update()
    {
        if (S.Phase == Phase.Over) return;
        S.Ticks++;
        S.Age += Tick;
        if (S.Phase == Phase.Splash)
        {
            // Let the lava swell up over the screen before the results appear.
            S.Lava -= Tick * 520 * Max(0, S.Age - .45f) * 2.6f;
            if (S.Age > 1.25f) { Set(Phase.Over); Tell(Ev.Over, S.Feet); }
            return;
        }
        Ledges();
        switch (S.Phase)
        {
            case Phase.Drop:
                S.Feet = new(LeftX, -40 + 410 * Min(1, Pow(S.Age / .42f, 2)));
                if (S.Age >= .42f) { S.LastLand = S.Ticks; Land(0, Lane.Left); }
                break;
            case Phase.Ready when S.Queued != Lane.None && S.Age >= .045f:
                bool straight = Abs(S.Feet.X - LaneX(S.Queued)) < 20;
                Leap(S.Queued, S.Row + 1, straight ? .235f : .3f);
                Tell(Ev.Jump, S.Feet, straight ? 0 : S.Side == Lane.Left ? -1 : 1);
                break;
            case Phase.Ready:
                if (S.Flow > 0 && S.Highest > 0 && (S.Ticks - S.LastLand) * Tick > FlowWindow) LoseFlow();
                break;
            case Phase.Jump:
                float t = Progress;
                bool spring = S.TargetRow > S.Row + 1;
                if (S.Clutching && S.At(S.TargetRow) is { } grab && grab.Kind(S.Side) == Kind.Glider) S.Target.X = GliderX(grab);
                float ease = 1 - Pow(1 - t, 1.55f);
                float x = spring ? S.Feet.X + (S.Target.X - S.Feet.X) * (1 - Exp(-13 * Tick)) : S.Origin.X + (S.Target.X - S.Origin.X) * ease;
                S.Feet = new(x, S.Origin.Y + (S.Target.Y - S.Origin.Y) * ease - 280 * t * (1 - t));
                if (t >= 1)
                {
                    S.Feet = S.Target;
                    if (!TryLand(S.TargetRow)) Fall(200);
                }
                break;
            case Phase.Fall:
                float old = S.Feet.Y;
                S.Speed = Map.Rule == Rule.Floaty ? Min(420, S.Speed + 900 * Tick) : Min(1050, S.Speed + 2200 * Tick);
                S.Feet.Y += S.Speed * Tick;
                if (S.Drift != Lane.None) S.Feet.X += (LaneX(S.Drift) - S.Feet.X) * (1 - Exp(-9 * Tick));
                int row = (int)Ceiling((Ground - S.Feet.Y) / Step);
                if (RowY(row) >= old && TryLand(row)) LoseFlow();
                break;
            case Phase.Rocket:
                float speed = 300 + 560 * Min(1, S.Age * 3);
                S.Feet.X += (160 + 26 * Sin(S.Age * 7) - S.Feet.X) * (1 - Exp(-9 * Tick));
                S.Feet.Y -= speed * Tick;
                Reach(Math.Min(S.TargetRow - 1, (int)((Ground - S.Feet.Y) / Step)));
                if (S.Feet.Y <= RowY(S.TargetRow) - 24)
                {
                    var side = S.Queued != Lane.None ? S.Queued : S.Feet.X < 160 ? Lane.Left : Lane.Right;
                    S.Row = S.TargetRow - 1;
                    S.ImmuneEnd = S.Ticks + Seconds(1.2f);
                    Leap(side, S.TargetRow, .22f);
                }
                break;
        }
        PickUp();
        Hazards();
        Rise();
    }

    void Rise()
    {
        if (S.Highest == 0) return;
        if (!Frozen)
        {
            float speed = LavaSpeed(Map.Pace(S.Highest)) * Map.Lava * (Surging ? 1.25f : 1);
            if (Map.Rule == Rule.Waves) speed *= Wave;
            // Lava far below the screen hurries to catch up instead of teleporting.
            speed += Max(0, S.Lava - (RowY(S.Highest) + Clearance(S.Highest))) * 4;
            S.Lava -= speed * Tick;
        }
        float goal = Min(RowY(S.Highest) - 300, S.Phase == Phase.Rocket ? S.Feet.Y - 420 : float.MaxValue);
        goal = Max(goal, S.Feet.Y - 420);
        S.Camera += (goal - S.Camera) * (1 - Exp(-(S.Phase == Phase.Rocket ? 9 : 11) * Tick));
        float gap = S.Lava - S.Feet.Y;
        if (gap < 30 && S.Phase != Phase.Rocket) S.Singed = true;
        else if (gap > 85 && S.Singed) { S.Singed = false; S.Close++; Tell(Ev.Close, S.Feet); }
        if (gap > 0 || S.Phase == Phase.Rocket) return;
        if (S.Shield)
        {
            // The bubble bursts on the lava and throws the rabbit clear.
            S.Shield = false;
            Tell(Ev.Pop, S.Feet);
            Launch(4);
            return;
        }
        Tell(Ev.Death, S.Feet);
        Set(Phase.Splash);
    }
}
