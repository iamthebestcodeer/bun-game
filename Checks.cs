static class Checks
{
    public static int Run()
    {
        static void Require(bool ok, string description)
        {
            if (!ok) throw new InvalidOperationException(description);
        }
        for (int j = 0; j <= 100; j++)
        {
            var (a, b) = Soundtrack.Gains(j / 100f);
            Require(MathF.Abs(a * a + b * b - 1) < .0001f, "Constant-power crossfade");
            if (j == 50) Require(a > .7f && b > .7f, "Tracks overlap");
        }
        var original = new Climb(100, _ => { });
        original.Start();
        for (int j = 0; j < 60; j++) original.Update();
        original.Move(Lane.Left);
        for (int j = 0; j < 38; j++) original.Update();
        original.Move(Lane.Left);
        for (int j = 0; j < 13; j++) original.Update();
        var profile = new SaveData(99, true, 3, original.Snapshot());
        var json = System.Text.Json.JsonSerializer.Serialize(profile, SaveJson.Default.SaveData);
        var data = System.Text.Json.JsonSerializer.Deserialize(json, SaveJson.Default.SaveData);
        var loaded = new Climb(101, _ => { });
        Require(data is { Best: 99, Muted: true, Song: 3 } && loaded.Restore(data.Run), "Load saved game");
        Require(loaded.State == Phase.Jump && loaded.Feet == original.Feet
            && loaded.Remaining(1, Lane.Left) == original.Remaining(1, Lane.Left)
            && loaded.Enemy(10) == original.Enemy(10), "Restore mid-jump, ledge timers and hazards");
        for (int j = 0; j < 30; j++) { loaded.Update(); original.Update(); }
        Require(loaded.Row == 2 && loaded.Feet == original.Feet && loaded.Lava == original.Lava, "Resume the jump");
        var g = new Climb(42, _ => { });
        void Tick(int count) { for (int i = 0; i < count; i++) g.Update(); }
        g.Start();
        Tick(300);
        Require(g.Floors[0] == Lane.Both && g.State == Phase.Ready, "Starting floor stays solid");
        g.Floors[1] = Lane.Both;
        g.Move(Lane.Left);
        Tick(30);
        Require(g.Row == 1, "Landed on the left ledge");
        Tick(90);
        Require(g.Remaining(1, Lane.Left) == .5f, "Countdown halfway");
        Tick(60);
        Require(g.Remaining(1, Lane.Left) is > .15f and < .18f && g.Remaining(1, Lane.Right) == 1, "Only touched ledge fades");
        Tick(30);
        Require(g.State == Phase.Fall && g.Floors[1] == Lane.Right, "Ledge vanished under rabbit");
        Require(g.Breaks.Count == 1, "Debris starts on collapse");
        Tick(52);
        Require(g.Breaks.Count == 0, "Debris clears after falling");
        g.Start();
        Tick(64);
        Require(g.Floors[1] == Lane.Left && g.Remaining(1, Lane.Left) == 1, "Ledge restored after restart");
        // Interrupt a crossing over the gap with both destination ledges intact.
        foreach (Lane from in new[] { Lane.Left, Lane.Right })
        {
            g.Start();
            Tick(64);
            g.Floors[1] = g.Floors[2] = Lane.Both;
            g.Move(from);
            Tick(50);
            g.Move(from == Lane.Left ? Lane.Right : Lane.Left);
            Tick(13);
            g.Enemies[2] = -(g.Time + Climb.Tick) * Climb.EnemySpeed(2);
            Tick(1);
            Require(g.State == Phase.Fall && g.Feet.X is > 129 and < 191, "Midair collision above gap");
            Tick(12);
            Require(g.State == Phase.Fall && g.Feet.Y > Climb.Ground - 2 * Climb.Step,
                "No phantom landing between ledges");
            Tick(40);
            Require(g.State == Phase.Ready && g.Row == 0 && g.Score == 2, "Land only on solid ground");
        }
        // Keep the obstacle sequence of the original climb test independent.
        g = new Climb(42, _ => { });
        g.Start();
        Tick(64);
        Require(g.State == Phase.Ready && g.Row == 0, "Starting floor");
        g.Move(Lane.Left);
        Tick(50);
        Require(g.Score == 2, "First jump");
        g.Move(Lane.Right);
        Tick(100);
        Require(g.Row == 0 && g.Score == 2, "Miss and recover");
        g.Move(Lane.Left);
        Tick(50);
        g.Drop();
        Tick(40);
        Require(g.Row == 0, "Drop through ledge");
        Tick(400);
        Require(g.State == Phase.Result, "Lava and game over");
        g.Start();
        Tick(60);
        Require(g.Score == 0, "Restart");
        Require(Climb.Lifetime(1) > Climb.Lifetime(40) && Climb.Lifetime(40) > Climb.Lifetime(100)
            && Climb.LavaSpeed(100) > Climb.LavaSpeed(40), "Difficulty increases");
        for (int i = 1; i <= 120; i++)
        {
            // Force a safe crossing at each hazard so this tests the late-game pace.
            // The collision case below puts a ghost directly on the player.
            Lane next = g.Floors[i];
            if (next == Lane.Both) next = Lane.Left;
            if (g.Enemies.ContainsKey(i))
                g.Enemies[i] = MathF.PI / 2 - (g.Time + .25f) * Climb.EnemySpeed(i);
            g.Move(next);
            Tick(47);
            Require(g.Row == i, $"Climbing row {i}, reached {g.Row}, {g.State}, {g.Immunity}, {g.Lava-g.Feet.Y}");
        }
        Require(g.Floors.Count <= 25, "Bounded tower");
        g.Enemies[g.Row] = (g.Side == Lane.Left ? -1 : 1) * MathF.PI / 2 - g.Time * Climb.EnemySpeed(g.Row);
        Tick(1);
        Require(g.Immunity > 0 && g.State == Phase.Fall, "Enemy knockback");
        Console.WriteLine("Passed save and resume, fading ledges, movement, fall, lava, restart, 120 floors, and enemy checks.");
        return 0;
    }
}
