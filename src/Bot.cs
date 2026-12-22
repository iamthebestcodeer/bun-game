/// <summary>
/// Plays the real rules by imagining a few moves ahead. A perfect bot proves every stretch can be
/// climbed. A sloppy one, with human reaction times and mistakes, shows how hard it feels.
/// </summary>
sealed class Bot(Climb game, float mistakes = 0, int slowest = 0, int seed = 1)
{
    readonly Random random = new(seed);
    int actAt = -1;
    Lane plan;
    int fell = -1;

    public void Think()
    {
        var s = game.S;
        if (actAt >= 0)
        {
            if (s.Ticks < actAt) return;
            actAt = -1;
            if (s.Phase == Phase.Ready) game.Move(plan);
            return;
        }
        if (s.Phase == Phase.Fall && slowest > 0) { Catch(s); return; }
        fell = -1;
        if (s.Phase == Phase.Jump && s.TargetRow > s.Row + 1 && s.Ticks % 6 == 0) { Steer(); return; }
        if (s.Phase != Phase.Ready || s.Queued != Lane.None) return;
        var choice = Choose(s, 2);
        if (choice == Lane.None)
        {
            // Trapped on a dying ledge: a risky move beats standing still.
            var under = s.At(s.Row)!;
            if (game.Remaining(under, game.Standing(under)) > .12f) return;
            choice = Choose(s, 1);
            if (choice == Lane.None) return;
        }
        if (random.NextSingle() < mistakes) choice ^= Lane.Both;
        plan = choice;
        actAt = s.Ticks + (slowest == 0 ? 0 : random.Next(slowest / 3, slowest));
    }

    /// <summary>People save a fall late and not every time. The perfect bot never does, so it proves the tower alone is fair.</summary>
    void Catch(RunState s)
    {
        if (fell < 0) fell = s.Ticks + (random.NextSingle() < mistakes * 5 ? 9999 : slowest / 2 + random.Next(slowest));
        if (s.Ticks < fell) return;
        foreach (Lane lane in new[] { Lane.Left, Lane.Right })
            if (game.CanClutch(lane) && s.At((int)MathF.Ceiling((Climb.Ground - s.Feet.Y) / Climb.Step))!.Kind(lane) != Kind.Thorn) { game.Move(lane); return; }
    }

    void Steer()
    {
        foreach (Lane lane in new[] { game.S.Side, game.S.Side ^ Lane.Both })
        {
            var g = Climb.Imagine(game.S);
            g.Move(lane);
            if (!Lands(g, game.S.TargetRow)) continue;
            game.Move(lane);
            return;
        }
    }

    static Lane Choose(RunState s, int depth)
    {
        Lane best = Lane.None;
        int score = -1;
        foreach (Lane lane in new[] { Lane.Left, Lane.Right })
        {
            var g = Climb.Imagine(s);
            g.Move(lane);
            if (!Lands(g, s.Row + 1)) continue;
            if (depth > 1 && !HasExit(g.S, depth - 1)) continue;
            if (g.S.Carrots - s.Carrots <= score) continue;
            score = g.S.Carrots - s.Carrots;
            best = lane;
        }
        return best;
    }

    static bool HasExit(RunState s, int depth)
    {
        if (s.Phase != Phase.Ready) return true;
        var g = Climb.Imagine(s);
        for (int wait = 0; wait < 10; wait++)
        {
            if (Choose(g.S, depth) != Lane.None) return true;
            for (int i = 0; i < 9; i++) g.Update();
            if (g.S.Phase != Phase.Ready) return false;
        }
        return false;
    }

    static bool Lands(Climb g, int row)
    {
        var shield = g.S.Shield;
        for (int i = 0; i < 280; i++) // Long enough for one mushroom to bounce into another.
        {
            g.Update();
            if (g.S.Phase is Phase.Fall or Phase.Splash || g.S.Shield != shield && shield) return false;
            if (g.S.Phase == Phase.Rocket) return true;
            if (g.S.Phase == Phase.Ready && g.S.Row >= row)
            {
                for (int j = 0; j < 6; j++) g.Update();
                return g.S.Phase is Phase.Ready or Phase.Rocket;
            }
        }
        return false;
    }

    /// <summary>Print how far different kinds of player get. Run with --tune.</summary>
    public static int Tune()
    {
        (string, float, int)[] players = [("perfect", 0f, 0), ("expert", .01f, 18), ("good", .03f, 26), ("casual", .06f, 38), ("new", .11f, 55)];
        for (int map = 0; map < Courses.All.Length; map++)
        foreach (var (name, mistakes, slowest) in players)
        {
            if (name == "perfect") Console.WriteLine($"-- {Courses.All[map].Name}");
            const int runs = 60;
            int course = map;
            var rows = new int[runs];
            var carrots = new int[runs];
            var seconds = new float[runs];
            var causes = new Dictionary<string, int>();
            int saves = 0;
            Parallel.For(0, runs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                string last = "";
                Climb g = null!;
                g = new Climb(h =>
                {
                    if (h.Kind == Ev.Hit) last = $"{g.S.At((int)MathF.Ceiling((Climb.Ground - h.At.Y - 20) / Climb.Step))?.Foe}/{g.S.Bite}";
                    else if (h.Kind == Ev.Death) lock (causes) { string c = last; causes[c] = causes.GetValueOrDefault(c) + 1; }
                    else if (h.Kind == Ev.Land) last = "missed";
                    if (h.Kind == Ev.Clutch) Interlocked.Increment(ref saves);
                });
                g.Start((uint)(i * 7919 + 13), map: course);
                var bot = new Bot(g, mistakes, slowest, i);
                while (g.S.Phase != Phase.Over && g.S.Highest < 500 && g.S.Ticks < 120 * 900) { bot.Think(); g.Update(); }
                (rows[i], carrots[i], seconds[i]) = (g.S.Highest, g.S.Carrots, g.Time);
            });
            Array.Sort(rows);
            Array.Sort(carrots);
            Array.Sort(seconds);
            Console.WriteLine($"{name,-8} floors p10 {rows[6],3}  median {rows[30],3}  p90 {rows[54],3}  best {rows[^1],3}   carrots {carrots[30],4}   time {seconds[30],4:0}s   clutches {saves / (float)runs:0.0} a run   " +
                string.Join(" ", causes.OrderByDescending(c => c.Value).Take(4).Select(c => $"{c.Key}:{c.Value}")));
        }
        return 0;
    }
}
