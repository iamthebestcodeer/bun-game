using System.Numerics;

/// <summary>Plays the rules without a window. Runs in CI against the finished native builds.</summary>
static class Checks
{
    static void Require(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Failed: " + what);
    }

    readonly record struct Rig(Climb G, List<Happening> Log)
    {
        public void Tick(int n) { for (int i = 0; i < n; i++) G.Update(); }
        public bool Saw(Ev kind) => Log.Any(h => h.Kind == kind);
    }

    /// <summary>A plain tower with solid ledges both sides, standing on a chosen floor.</summary>
    static Rig Plain(int row = 0, uint seed = 3)
    {
        var log = new List<Happening>();
        var g = new Climb(log.Add);
        g.Start(seed);
        for (int i = 0; i < 60; i++) g.Update();
        if (row > 0) g.Warp(row + 1);
        foreach (var f in g.S.Floors)
        {
            f.Left = f.Right = Kind.Solid;
            f.LeftItem = f.RightItem = Item.None;
            f.Foe = Foe.None;
        }
        g.S.Lava = Climb.RowY(g.S.Row) + 900;
        log.Clear();
        return new(g, log);
    }

    public static int Run()
    {
        Tower.ParseAll();
        Music();
        Ledges();
        Collisions();
        PowerUps();
        Hazards();
        Endings();
        Saves();
        Rewards();
        Maps();
        Climbable();
        Console.WriteLine("Passed music, ledges, collisions, power-ups, hazards, endings, saves, rewards, maps and climbability checks.");
        return 0;
    }

    static void Music()
    {
        for (int i = 0; i <= 100; i++)
        {
            var (a, b) = Soundtrack.Gains(i / 100f);
            Require(MathF.Abs(a * a + b * b - 1) < .0001f, "crossfades keep a constant level");
        }
        Require(Soundtrack.Choose(0, 0) == "boardwalk" && Soundtrack.Choose(0, 1) == "overdrive", "Auto opens on Boardwalk, then Overdrive");
        for (int song = 0; song < 8; song++)
            for (int area = 0; area < 6; area++)
                Require(File.Exists(Path.Combine(AppContext.BaseDirectory, "assets", Soundtrack.Choose(song, area) + ".ogg")) || OperatingSystem.IsBrowser(), "every song is packaged");
    }

    static void Ledges()
    {
        var r = Plain();
        r.Tick(400);
        Require(r.G.S.Phase == Phase.Ready && r.G.S.Row == 0, "the starting floor never breaks");
        r.G.Move(Lane.Left);
        r.Tick(45);
        Require(r.G.S.Row == 1 && r.G.S.Phase == Phase.Ready, "landed on the first ledge");
        r.Tick(Climb.Lifetime(1) - 30);
        Require(r.G.S.Phase == Phase.Ready && r.G.Remaining(r.G.S.At(1)!, Lane.Left) is > 0 and < .3f, "a touched ledge wears down");
        Require(r.G.Remaining(r.G.S.At(1)!, Lane.Right) == 1, "the ledge across is untouched");
        r.Tick(30);
        Require(r.G.S.Phase == Phase.Fall && r.Saw(Ev.Break), "it breaks under the rabbit");
        r.Tick(150);
        Require(r.G.S.At(1)!.Left == Kind.Solid && r.G.S.Row == 0, "it grows back after the fall");
        Require(Climb.Lifetime(1) > Climb.Lifetime(60) && Climb.Lifetime(60) > Climb.Lifetime(200) && Climb.LavaSpeed(200) > Climb.LavaSpeed(20), "the climb gets harder");
        // Whatever has to be timed, the ledge before it lasts long enough to see an opening.
        r = Plain(280);
        r.G.S.At(281)!.Left = Kind.Phase;
        Require(r.G.Life(r.G.S.At(280)!, Lane.Left) >= 116, "late ledges wait for a timed floor");
        r = Plain(5);
        r.G.S.At(6)!.Right = Kind.Glider;
        r.G.S.At(6)!.Left = Kind.None;
        for (int i = 0; i < 400 && !(r.G.GliderX(r.G.S.At(6)!) < 90 && r.G.S.Phase == Phase.Ready); i++) { r.G.S.Floors.ForEach(f => f.LeftEnd = 0); r.Tick(1); }
        r.G.Move(Lane.Left);
        r.Tick(36);
        Require(r.G.S.Row == 6 && r.G.S.Phase == Phase.Ready, "a glider can be boarded");
        float x = r.G.S.Feet.X;
        for (int i = 0; i < 170 && r.G.S.Feet.X < x + 100; i++) { r.G.S.At(6)!.LeftEnd = 0; r.Tick(1); }
        Require(r.G.S.Feet.X >= x + 100 && r.G.S.Phase == Phase.Ready, "and carries the rabbit");
    }

    static void Collisions()
    {
        // The reported bug: a hit above the gap must never leave the rabbit floating there.
        foreach (Lane from in new[] { Lane.Left, Lane.Right })
        {
            var r = Plain();
            r.G.Move(from);
            r.Tick(45);
            r.G.Move(from ^ Lane.Both);
            r.Tick(14);
            Require(r.G.S.Phase == Phase.Jump, "crossing the gap");
            var f = r.G.S.At(2)!;
            f.Foe = Foe.Bat;
            f.Offset = -r.G.Time * (2 + 2 * .009f);
            for (int i = 0; i < 6 && !r.Saw(Ev.Hit); i++) r.Tick(1);
            Require(r.Saw(Ev.Hit) && r.G.S.Phase == Phase.Fall && r.G.S.Feet.X is > 132 and < 188, "hit by a bat above the gap");
            float y = r.G.S.Feet.Y;
            r.Tick(12);
            Require(r.G.S.Feet.Y > y + 20, "falls straight away");
            r.Tick(60);
            Require(r.G.S.Phase == Phase.Ready && r.G.S.Row == 0, "and lands only on solid ground");
        }
        var miss = Plain(3);
        miss.G.S.At(4)!.Right = Kind.None;
        miss.G.Move(Lane.Right);
        miss.Tick(100);
        Require(miss.G.S.Phase == Phase.Ready && miss.G.S.Row == 3 && miss.G.S.Highest == 3, "a missed jump lands on the ledge below");
        // The same miss again, saved by pressing the side that does have a ledge.
        miss = Plain(3);
        miss.G.S.At(4)!.Right = Kind.None;
        miss.G.Move(Lane.Right);
        for (int i = 0; i < 100 && miss.G.S.Phase != Phase.Fall; i++) miss.Tick(1);
        miss.Tick(8);
        Require(!miss.G.CanClutch(Lane.Right) && miss.G.CanClutch(Lane.Left), "only a real ledge can be grabbed");
        miss.G.Move(Lane.Left);
        miss.Tick(40);
        Require(miss.G.S.Phase == Phase.Ready && miss.G.S.Row == 4 && miss.Saw(Ev.Clutch) && !miss.G.S.Clutched, "a fall can be saved");
        miss.G.S.At(4)!.Left = Kind.None;
        miss.Tick(4);
        miss.G.S.Clutched = true;
        miss.G.S.At(4)!.Left = Kind.Solid;
        Require(miss.G.S.Phase == Phase.Fall && !miss.G.CanClutch(Lane.Left), "but only once per fall");
        foreach (bool late in new[] { false, true })
        {
            miss = Plain(3);
            miss.G.S.At(4)!.Right = miss.G.S.At(3)!.Right = Kind.None;
            miss.G.Move(Lane.Right);
            for (int i = 0; i < 100 && miss.G.S.Phase != Phase.Fall; i++) miss.Tick(1);
            if (late) miss.Tick(24); else miss.G.Move(Lane.Right);
            Require(miss.G.S.Phase == Phase.Fall && !miss.G.CanClutch(Lane.Left), late ? "a slow press is too late" : "a wrong press wastes the try");
        }
        miss = Plain(3);
        miss.Tick(5);
        miss.G.Drop();
        miss.Tick(5);
        Require(miss.G.S.Phase == Phase.Fall, "S drops through a ledge");
    }

    static void PowerUps()
    {
        Rig With(Item item)
        {
            var r = Plain(20);
            r.G.S.At(21)!.LeftItem = item;
            r.G.Move(Lane.Left);
            r.Tick(45);
            return r;
        }
        var bubble = With(Item.Bubble);
        Require(bubble.G.S.Shield, "bubble picked up");
        bubble.G.S.Lava = bubble.G.S.Feet.Y - 1;
        bubble.Tick(1);
        Require(!bubble.G.S.Shield && bubble.G.S.Phase == Phase.Rocket, "a bubble throws you clear of the lava");
        bubble.Tick(200);
        Require(bubble.G.S.Highest >= 25, "and up to safety");

        var rocket = Plain(20);
        rocket.G.S.At(21)!.LeftItem = Item.Rocket;
        rocket.G.S.At(24)!.Foe = Foe.Wheel;
        rocket.G.Move(Lane.Left);
        rocket.Tick(260);
        Require(rocket.G.S.Highest >= 29 && rocket.G.S.Phase == Phase.Ready && rocket.G.S.Smashed == 1, "a rocket climbs, smashes and lands");

        var frost = With(Item.Frost);
        float lava = frost.G.S.Lava;
        frost.Tick(100);
        Require(frost.G.Frozen && frost.G.S.Lava == lava, "freeze stops the lava");

        var magnet = With(Item.Magnet);
        magnet.G.S.At(22)!.RightItem = Item.Carrot;
        magnet.Tick(2);
        Require(magnet.G.S.Carrots == 1, "a magnet reaches the far ledge");

        var flow = Plain();
        for (int i = 1; i <= 12; i++)
        {
            flow.G.S.At(i)!.SetItem(Lane.Left, i == 12 ? Item.Carrot : Item.None);
            flow.G.S.At(i)!.Left = Kind.Solid;
            flow.G.S.At(i)!.Foe = Foe.None;
            flow.G.Move(Lane.Left);
            flow.Tick(42);
        }
        Require(flow.G.Multiplier == 2 && flow.G.S.Carrots == 2, "quick climbing doubles carrots");
        flow.G.S.At(12)!.LeftEnd = 0;
        flow.Tick(80);
        flow.G.S.At(12)!.LeftEnd = 0;
        flow.Tick(110);
        Require(flow.G.S.Flow == 0, "standing around ends the flow");
    }

    static void Hazards()
    {
        var spring = Plain(10);
        spring.G.S.At(11)!.Left = Kind.Spring;
        spring.G.Move(Lane.Left);
        spring.Tick(50);
        spring.G.Move(Lane.Right);
        spring.Tick(75);
        Require(spring.G.S.Row == 14 && spring.G.S.Side == Lane.Right, "a mushroom launches three floors and can be steered");

        var thorn = Plain(10);
        thorn.G.S.At(11)!.Left = Kind.Thorn;
        thorn.G.Move(Lane.Left);
        thorn.Tick(40);
        Require(thorn.Saw(Ev.Hit), "thorns hurt");

        var spikes = Plain(10);
        spikes.G.S.At(10)!.Left = Kind.Spikes;
        for (int i = 0; i < 300 && !spikes.Saw(Ev.Hit); i++) { spikes.G.S.At(10)!.LeftEnd = 0; spikes.Tick(1); }
        Require(spikes.Saw(Ev.Hit), "spikes hurt when they are up");

        var ice = Plain(10);
        (ice.G.S.At(11)!.Foe, ice.G.S.At(11)!.FoeSide) = (Foe.Icicle, Lane.Left);
        for (int i = 0; i < 200 && !ice.Saw(Ev.Hit); i++) { ice.G.S.At(10)!.LeftEnd = 0; ice.Tick(1); }
        Require(ice.Saw(Ev.Crack) && ice.Saw(Ev.Hit), "an icicle shakes, then falls on whoever stays");

        var toad = Plain(10);
        (toad.G.S.At(10)!.Foe, toad.G.S.At(10)!.FoeSide) = (Foe.Toad, Lane.Right);
        for (int i = 0; i < 400 && !toad.Saw(Ev.Hit); i++) { toad.G.S.At(10)!.LeftEnd = 0; toad.Tick(1); }
        Require(toad.Saw(Ev.Lash) && toad.Saw(Ev.Hit), "a toad reaches the other ledge");

        // Gulp always warns first, and always leaves the row he is not biting safe.
        var gulp = Plain(78);
        int warned = -1, struck = -1;
        for (int i = 0; i < 400 && struck < 0; i++)
        {
            gulp.G.S.At(gulp.G.S.Row)!.LeftEnd = 0;
            gulp.Tick(1);
            if (warned < 0 && gulp.Saw(Ev.Warn)) warned = i;
            if (gulp.Saw(Ev.Strike)) struck = i;
        }
        Require(struck - warned >= 80 && !gulp.Saw(Ev.Hit), "Gulp warns well before he strikes");
    }

    static void Endings()
    {
        var r = Plain(4);
        r.G.S.Lava = r.G.S.Feet.Y + 5;
        r.Tick(20);
        Require(r.G.S.Phase == Phase.Splash && r.Saw(Ev.Death), "lava ends the climb");
        r.Tick(200);
        Require(r.G.S.Phase == Phase.Over && !r.G.InRun, "and shows the results");
        r.G.Start(9);
        r.Tick(60);
        Require(r.G.S is { Highest: 0, Carrots: 0, Phase: Phase.Ready }, "a new climb starts clean");
        var top = Plain(Tower.Surface - 1);
        top.G.Move(Lane.Left);
        top.Tick(45);
        Require(top.Saw(Ev.Surface), "the surface can be reached");
        for (int i = 0; i < 40; i++)
        {
            foreach (var f in top.G.S.Floors) { f.Left = Kind.Solid; f.Foe = Foe.None; f.LeftItem = Item.None; }
            top.G.S.Bite = Bite.Away;
            top.G.Move(Lane.Left);
            top.Tick(42);
        }
        Require(top.G.S.Highest >= Tower.Surface + 38 && top.G.S.Floors.Count < 40, "the sky goes on in bounded memory");
    }

    static void Saves()
    {
        // Resume in the middle of a jump and stay in step with the original, hazards and all.
        for (uint seed = 1; seed < 8; seed++)
        {
            var g = new Climb();
            g.Start(seed);
            g.Warp(30 + (int)seed * 38);
            var pilot = new Bot(g);
            for (int i = 0; i < 400 || (g.S.Phase != Phase.Jump && i < 700); i++) { pilot.Think(); g.Update(); }
            if (!g.InRun) continue;
            var profile = Profile.Parse(new Profile { Best = 99, Carrots = 12, Muted = true, Song = 3, Run = g.S }.ToJson());
            var copy = new Climb();
            Require(profile is { Best: 99, Carrots: 12, Muted: true, Song: 3 } && copy.Restore(profile.Run), "a save loads");
            for (int i = 0; i < 500; i++)
            {
                if (i % 40 == 0) { var lane = i % 80 == 0 ? Lane.Left : Lane.Right; g.Move(lane); copy.Move(lane); }
                g.Update();
                copy.Update();
                Require(copy.S.Feet == g.S.Feet && copy.S.Lava == g.S.Lava && copy.S.Phase == g.S.Phase && copy.S.Rng == g.S.Rng, "a resumed climb plays on identically");
            }
        }
        var old = Profile.Import("""{"Best":560,"Muted":true,"Song":2,"Run":null}""");
        Require(old is { Best: 280, Muted: true, Song: 2, Run: null }, "scores from version 1 carry over as floors");
        var odd = Profile.Parse("""{"Best":-4,"Carrots":-9,"Skin":77,"Skins":null,"Perks":[9],"Music":400,"Run":{"Phase":2,"Floors":[]}}""");
        Require(odd is { Best: 0, Carrots: 0, Skin: 0, Music: 10, Run: null } && odd.Perks.Length == 4 && odd.Skins.Contains(0), "damaged values are repaired");
        var a = new Climb();
        var b = new Climb();
        var monday = new DateTime(2026, 12, 21);
        a.Start(Courses.Seed(monday), null, true, Courses.On(monday));
        b.Start(Courses.Seed(monday), null, true, Courses.On(monday));
        Require(a.S.Floors.Zip(b.S.Floors).All(p => p.First.Left == p.Second.Left && p.First.Foe == p.Second.Foe && p.First.Offset == p.Second.Offset), "a daily tower is the same for everyone");
    }

    static void Rewards()
    {
        var p = new Profile { Best = 45 };
        Require(Feats.Check(p, null).Count() == 2 && p.Carrots == 50 && !Feats.Check(p, null).Any(), "feats pay once");
        Require(!Burrow.Buy(p, 1) && p.Carrots == 50, "no buying on credit");
        p.Carrots = 230;
        Require(Burrow.Buy(p, 1) && Burrow.Buy(p, 1) && p is { Carrots: 10 } && p.Perks[1] == 2, "upgrades cost what they say");
        Require(Feats.All.Select(f => f.Id).Distinct().Count() == Feats.All.Length && Burrow.Skins.Length == 8, "the shop is in order");
    }

    static void Maps()
    {
        var week = Enumerable.Range(0, 7).Select(i => Courses.On(new DateTime(2026, 12, 21).AddDays(i))).ToList();
        Require(week.Distinct().Count() == 7 && !week.Contains(0), "a week of daily climbs has seven different maps");
        Require(Courses.On(new(2026, 12, 21)) == Courses.On(new(2026, 12, 28)) && Courses.Seed(new(2026, 12, 21)) != Courses.Seed(new(2026, 12, 28)), "a map comes back with a new layout");
        foreach (var map in Courses.All)
        {
            Require(map.Zones[0].Start == 0 && map.Zones[^1] == new Zone(5, Tower.Surface) && map.Zones.Zip(map.Zones.Skip(1)).All(p => p.First.Start + 30 < p.Second.Start && p.First.Area != p.Second.Area), $"{map.Name} has its areas in order");
            Require(map.Opening.Split(' ').Length < map.Zones[1].Start && map.Lairs.All(l => map.Zones.All(z => z.Start < l.From - 1 || z.Start > l.To)), $"{map.Name} leaves room for its opening and gates");
        }
        // Each map's own rule.
        Rig On(Rule rule) { var r = Plain(20); r.G.S.Map = Array.FindIndex(Courses.All, c => c.Rule == rule); return r; }
        float Dropped(Rule rule) { var r = On(rule); r.G.S.Floors.ForEach(f => f.Left = f.Right = Kind.None); float y = r.G.S.Feet.Y; r.Tick(30); return r.G.S.Feet.Y - y; }
        Require(Dropped(Rule.Floaty) < Dropped(Rule.None) * .6f, "falls are floaty on the mushroom map");
        var ice = On(Rule.Ice);
        ice.Tick(60);
        Require(ice.G.S.Feet.X is > 90 and < 100 && ice.G.S.Phase == Phase.Ready, "ice slides the rabbit");
        for (int i = 0; i < 200 && ice.G.S.Phase == Phase.Ready; i++) { ice.G.S.At(20)!.LeftEnd = 0; ice.Tick(1); }
        Require(ice.G.S.Phase == Phase.Fall, "and off the edge in the end");
        var cool = On(Rule.Cool);
        cool.G.S.Lava = cool.G.S.Feet.Y + 200;
        cool.G.S.At(20)!.LeftItem = Item.Gold;
        cool.Tick(2);
        Require(cool.G.S.Lava > cool.G.S.Feet.Y + 230 && cool.G.S.Carrots == 5, "carrots push the lava back");
        var waves = On(Rule.Waves);
        float total = 0;
        for (int i = 0; i < 720; i++) { waves.G.S.Ticks = i; total += waves.G.Wave; }
        Require(MathF.Abs(total / 720 - 1) < .01f, "waves even out");
        var down = Courses.All.First(c => c.Rule == Rule.Downhill);
        Require(Climb.LavaSpeed(down.Pace(0)) > Climb.LavaSpeed(down.Pace(280)) && down.Pace(350) == 350, "the wrong way up gets easier");
        var run = new Climb();
        run.Start(5, null, true, 3);
        for (int i = 0; i < 80; i++) run.Update();
        var back = new Climb();
        Require(back.Restore(Profile.Parse(new Profile { Run = run.S }.ToJson()).Run) && back.Map == Courses.All[3] && back.S.Daily, "a saved daily keeps its map");
        run.S.Map = 99;
        Require(!run.S.Valid(), "an unknown map is refused");
    }

    static void Climbable()
    {
        // A careful player must be able to get through every area. Try many towers from each gate.
        const int tries = 16;
        for (int map = 0; map < Courses.All.Length; map++)
        foreach (var zone in Courses.All[map].Zones)
        {
            int made = 0, start = zone.Start + 1;
            for (uint seed = 1; seed <= tries; seed++)
            {
                var g = new Climb();
                g.Start(seed * 977, map: map);
                g.Warp(start);
                var pilot = new Bot(g);
                while (g.InRun && g.S.Highest < start + 36 && g.S.Ticks < 9000) { pilot.Think(); g.Update(); }
                if (g.S.Highest >= start + 36) made++;
            }
            Require(made >= tries * 3 / 4, $"{Courses.All[map].Name} from floor {start} can be climbed ({made} of {tries})");
        }
    }
}
