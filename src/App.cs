using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static Raylib_cs.KeyboardKey;
using static System.MathF;

enum Screen { Title, Play, Paused, Results, Burrow, Feats, Settings, Daily }

/// <summary>Input, screens and the frame loop around the simulation.</summary>
sealed class App : IDisposable
{
    readonly Profile me = Profile.Load();
    readonly Kit kit = new();
    readonly Stage stage;
    readonly Ui ui;
    readonly Audio audio = new();
    readonly Soundtrack music;
    readonly HashSet<KeyboardKey> keys = [];
    readonly Queue<(string Head, string Line, int Reward)> toasts = new();
    readonly List<Happening> happened = new(32);

    Climb climb, demo;
    Bot pilot;
    Screen screen = Screen.Title, behind = Screen.Title;
    float clock, screenAge, toastAge, bannerAge = 9, hintAge = 9, accumulator, slow = 1, featWait;
    string banner = "", under = "", hint = "";
    int demoArea = 0;
    double previous = GetTime();
    Summary last;
    volatile bool quit;
    bool leaving, stickHeld;
#if BROWSER
    bool away;
    bool climbing;
    bool? next;
#endif
    /// <summary>Bare leaves only the logo and the rabbit on the title screen, for cover pictures.</summary>
    public bool Rehearsing, Bare;
    Bot? driver;
    int visits, driven, looked = -1;
    float ready;
#if !BROWSER
    float fastFrames;
    int target;
#endif

    readonly record struct Summary(int Floor, int Carrots, int Flow, int Smashed, float Seconds, bool Best, bool Daily, int OldBest, int Map);

    public bool Closing => quit;

    public App()
    {
        stage = new(kit) { Skin = me.Skin };
        ui = new(kit) { Sound = name => audio.Play(name, .8f) };
        music = new(me.Song);
        climb = new(happened.Add);
        demo = new();
        pilot = new(demo);
        if (me.Run != null && !climb.Restore(me.Run)) me.Run = null;
        Award(null);
        if (toasts.Count > 1)
        {
            // An imported save can earn several feats at once. Say so once.
            int earned = toasts.Sum(t => t.Reward);
            toasts.Clear();
            toasts.Enqueue(("Welcome back", $"Feats from your best, floor {me.Best}", earned));
        }
        Apply();
        ShowDemo();
        ui.Open("play");
#if !BROWSER
        if (me.Fullscreen) ToggleBorderlessWindowed();
#endif
    }

    void Apply()
    {
        audio.Volume = me.Muted ? 0 : me.Sounds / 8f;
        music.Volume = me.Muted ? 0 : me.Music / 8f;
        stage.Skin = me.Skin;
        stage.Detail = me.Detail;
        stage.Best = me.Best;
    }

    // ----- Flow between screens -----

    void Go(Screen next, string first = "")
    {
        screen = next;
        screenAge = 0;
        ui.Open(first);
    }

    void ShowDemo()
    {
        // The menus play over a live climb through a different area each time.
        demo.Start((uint)Random.Shared.Next(1, int.MaxValue));
        demo.Warp(demo.Map.Zones[demoArea++ % 6].Start + 3);
        pilot = new(demo);
        stage.Begin(demo);
    }

    void Start(bool daily)
    {
        if (climb.InRun) Bank(false);
        var today = DateTime.UtcNow;
        uint seed = daily ? Courses.Seed(today) : (uint)Random.Shared.Next(1, int.MaxValue);
        ready = 0;
        climb.Start(seed, daily ? null : me.Perks, daily, daily ? Courses.On(today) : 0);
        if (daily) climb.S.Day = Date(today);
        Enter();
        Announce((daily ? climb.Map.Name : climb.Map.NameAt(0)).ToUpperInvariant(), daily ? climb.Map.Twist : "The lava is waking up");
    }

    /// <summary>Climb again from the results, after a break if the site wants one.</summary>
    void Again()
    {
#if BROWSER
        if (Browser.Resting || next != null) return;
        if (Browser.Resting = Browser.Rest()) { next = last.Daily; return; }
#endif
        Start(last.Daily);
    }

    static string Date(DateTime day) => day.ToString("yyyyMMdd");

    void Enter()
    {
        stage.Begin(climb);
        looked = -1;
        happened.Clear();
        accumulator = 0;
        slow = 1;
        toastAge = 0;
        Go(Screen.Play);
    }

    void Resume()
    {
        if (stage.Game != climb) Enter();
        else Go(Screen.Play);
        // Count back in, unless a jump says the player is already ready.
        ready = Rehearsing ? 0 : 1.5f;
    }

    void Pause()
    {
        if (screen != Screen.Play || !climb.InRun) return;
#if BROWSER
        away = false;
#endif
        Go(Screen.Paused, "resume");
        Save();
    }

    /// <summary>Close the books on a climb. Carrots are kept even when a run is abandoned.</summary>
    void Bank(bool finished)
    {
        var s = climb.S;
        Award(s);
        bool best = !s.Daily && s.Highest > me.Best;
        last = new(s.Highest, s.Carrots, s.BestFlow, s.Smashed, climb.Time, best, s.Daily, me.Best, s.Map);
        me.Runs += finished ? 1 : 0;
        me.Floors += s.Highest;
        me.Gathered += s.Carrots;
        me.Carrots += s.Carrots;
        me.Smashed += s.Smashed;
        me.Springs += s.Springs;
        me.CloseCalls += s.Close;
        me.BestFlow = Math.Max(me.BestFlow, s.BestFlow);
        if (best) me.Best = s.Highest;
        if (s.Daily)
        {
            // A climb begun before midnight still belongs to the day it began.
            string today = s.Day == "" ? Date(DateTime.UtcNow) : s.Day;
            if (string.CompareOrdinal(today, me.DailyDay) > 0) (me.DailyDay, me.DailyBest) = (today, 0);
            int old = me.DailyDay == today ? me.DailyBest : 0;
            last = last with { Best = s.Highest > old, OldBest = old };
            if (me.DailyDay == today) me.DailyBest = Math.Max(old, s.Highest);
            me.MapBest[s.Map] = Math.Max(me.MapBest[s.Map], s.Highest);
        }
        me.Run = null;
        // A finished climb still has its splash to play out before the results appear.
        if (!finished) { s.Floors.Clear(); s.Phase = Phase.Over; }
        Award(null);
        Apply();
        Save();
    }

    void Award(RunState? run)
    {
        foreach (var feat in Feats.Check(me, run)) toasts.Enqueue((feat.Name, feat.Task, feat.Reward));
    }

    public void Save()
    {
        me.Run = climb.InRun ? climb.S : null;
        me.Song = music.Index;
        if (!Rehearsing) me.Save();
    }

    public void Suspend() { Pause(); Save(); }

    void Announce(string head, string line) => (banner, under, bannerAge) = (head, line, 0);

    // ----- Frame -----

    public void Frame(Vector2? touch)
    {
        double now = GetTime();
        float dt = driver != null ? 1 / 30f : Rehearsing ? 1 / 60f : (float)Math.Clamp(now - previous, 0, .1);
        previous = now;
        clock += dt;
        screenAge += dt;
        int width = Math.Max(1, GetScreenWidth()), height = Math.Max(1, GetScreenHeight());
        float scale = Min(width / 320f, height / 568f);
        var offset = new Vector2(width - 320 * scale, height - 568 * scale) / 2;
        // Small frames on game sites shrink the menus until their fine print can't be read.
        Kit.Least = Min(14, 11 * Kit.Sharp / scale);
        Read(touch, scale, offset);
        if (screen == Screen.Play && !Rehearsing && !IsWindowFocused() && climb.InRun)
        {
            Pause();
#if BROWSER
            away = true;
#endif
        }
        if (driver != null) Drive();
#if BROWSER
        // An ad has the player's attention. Keep the picture, but nothing moves or listens.
        if (Browser.Resting) { keys.Clear(); (ui.Tap, ui.Confirm, ui.X, ui.Y) = (false, false, 0, 0); accumulator = 0; dt = 0; }
        else if (next is { } daily) { next = null; Start(daily); }
#endif
        Controls();
        Simulate(dt);
        Tune(dt);
#if BROWSER
        // Looking away for a moment is not a break in play.
        bool busy = !Browser.Resting && ((screen == Screen.Play && climb.InRun) || (screen == Screen.Paused && away));
        if (busy != climbing) Browser.Playing(climbing = busy);
#endif

        BeginDrawing();
        ClearBackground(Color.Black);
        stage.Dim += (screen switch { Screen.Play => 1, Screen.Results => .5f, Screen.Title => Bare ? 1 : .72f, _ => .32f } - stage.Dim) * (1 - Exp(-9 * dt));
        stage.Shake = screen is Screen.Play or Screen.Results ? me.Shake / 2f : 0;
        stage.Draw(width, height, Math.Clamp(accumulator / Climb.Tick, 0, 1), dt * slow, screen == Screen.Paused);
        BeginMode2D(new Camera2D(offset, Vector2.Zero, 0, scale));
        ui.Begin(dt);
        switch (screen)
        {
            case Screen.Title: Title(); break;
            case Screen.Play: Hud(); break;
            case Screen.Paused: Hud(); PauseMenu(); break;
            case Screen.Results: Results(); break;
            case Screen.Burrow: BurrowMenu(); break;
            case Screen.Feats: FeatMenu(); break;
            case Screen.Daily: DailyMenu(); break;
            case Screen.Settings: SettingsMenu(); break;
        }
        if (!Bare) Toast(dt);
        EndMode2D();
        Meter.Mark();
        EndDrawing();
#if !BROWSER
        if (!Rehearsing) Pace(dt);
#endif
    }

    /// <summary>Developer tool: a bot plays the whole game, menus and all, to shake out crashes.</summary>
    public int Soak(int frames)
    {
        Rehearsing = true;
        driver = new(climb, .1f);
        for (int i = 0; i < frames; i++) Frame(null);
        Console.WriteLine($"{frames / 30 / 60} minutes played, {me.Runs} climbs, {visits} menu visits, best {me.Best}, {me.Carrots} carrots");
        return me.Runs > 0 && visits > 0 ? 0 : 1;
    }

    void Drive()
    {
        if (screen == Screen.Play)
        {
            if (climb.S.Ticks < driven) driver = new(climb, .03f + visits % 4 * .06f, 24, visits);
            driven = climb.S.Ticks;
            if (Random.Shared.Next(400) == 0) keys.Add(Escape);
            else if (climb.InRun) driver!.Think();
        }
        else if (screenAge > .6f && Random.Shared.Next(12) == 0)
        {
            visits++;
            int roll = Random.Shared.Next(10);
            if (roll < 4) (ui.X, ui.Y) = Random.Shared.Next(4) switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), _ => (0, -1) };
            else if (roll < 9 || screen == Screen.Title) ui.Confirm = true;
            else keys.Add(Escape);
        }
    }

    void Read(Vector2? touch, float scale, Vector2 offset)
    {
        keys.Clear();
        for (var key = GetKeyPressed(); key != 0; key = GetKeyPressed()) keys.Add((KeyboardKey)key);
        ui.Mouse = touch ?? (GetMousePosition() - offset) / scale;
#if BROWSER
        ui.Tap = touch.HasValue;
#else
        ui.Tap = IsMouseButtonPressed(MouseButton.Left);
#endif
        // Gamepads speak the same language as the keyboard.
        for (int pad = 0; pad < 2; pad++)
        {
            if (!IsGamepadAvailable(pad)) continue;
            void Map(GamepadButton button, KeyboardKey key) { if (IsGamepadButtonPressed(pad, button)) keys.Add(key); }
            Map(GamepadButton.LeftFaceLeft, Left);
            Map(GamepadButton.LeftFaceRight, Right);
            Map(GamepadButton.LeftFaceUp, Up);
            Map(GamepadButton.LeftFaceDown, Down);
            Map(GamepadButton.LeftTrigger1, Left);
            Map(GamepadButton.RightTrigger1, Right);
            Map(GamepadButton.RightFaceDown, Space);
            Map(GamepadButton.RightFaceRight, Backspace);
            Map(GamepadButton.MiddleRight, Escape);
            var stick = new Vector2(GetGamepadAxisMovement(pad, GamepadAxis.LeftX), GetGamepadAxisMovement(pad, GamepadAxis.LeftY));
            if (stick.Length() > .6f && !stickHeld)
                keys.Add(Abs(stick.X) > Abs(stick.Y) ? stick.X < 0 ? Left : Right : stick.Y < 0 ? Up : Down);
            stickHeld = stick.Length() > (stickHeld ? .4f : .6f);
        }
        ui.X = (keys.Contains(Right) || keys.Contains(D) ? 1 : 0) - (keys.Contains(Left) || keys.Contains(A) ? 1 : 0);
        ui.Y = (keys.Contains(Down) || keys.Contains(S) ? 1 : 0) - (keys.Contains(Up) || keys.Contains(W) ? 1 : 0);
        ui.Confirm = keys.Contains(KeyboardKey.Enter) || keys.Contains(Space) || keys.Contains(KpEnter);
        if (screen == Screen.Play) ui.X = ui.Y = 0;
        if (screen == Screen.Play) ui.Confirm = false;
    }

    void Controls()
    {
        if (keys.Contains(M)) { me.Muted = !me.Muted; Apply(); Save(); }
        if (keys.Contains(B)) { music.Next(); toasts.Enqueue(($"Now playing: {music.Name}", music.Index == 0 ? "Builds up as you climb" : "Press B for the next one", 0)); Save(); }
#if !BROWSER
        if (keys.Contains(F11) || (keys.Contains(KeyboardKey.Enter) && IsKeyDown(LeftAlt))) { me.Fullscreen = !me.Fullscreen; ToggleBorderlessWindowed(); ui.Confirm = false; }
#endif
        bool back = keys.Contains(Escape) || keys.Contains(Backspace);
        switch (screen)
        {
            case Screen.Play:
                if (back || keys.Contains(P) || (ui.Tap && ui.Mouse is { X: > 276, Y: < 46 })) { Pause(); break; }
                if (ready > 0 && screenAge > .15f && (ui.Tap || keys.Count > 0)) ready = 0;
                if (ui.Tap) climb.Move(ui.Mouse.X < 160 ? Lane.Left : Lane.Right);
                if (keys.Contains(A) || keys.Contains(Left)) climb.Move(Lane.Left);
                if (keys.Contains(D) || keys.Contains(Right)) climb.Move(Lane.Right);
                if (keys.Contains(W) || keys.Contains(Up) || keys.Contains(Space)) climb.MoveUp();
                if (keys.Contains(S) || keys.Contains(Down)) climb.Drop();
                break;
            case Screen.Paused:
                if (back || keys.Contains(P)) Resume();
                else if (keys.Contains(R)) Start(climb.S.Daily);
                break;
            case Screen.Results:
                if (back) Home();
                else if (keys.Contains(R) && screenAge > .3f) Again();
                break;
            case Screen.Title:
#if !BROWSER
                if (back) Leave(!leaving);
#endif
                break;
            default:
                if (back) { audio.Play("back"); Save(); Go(behind, behind == Screen.Title ? "play" : behind == Screen.Paused ? "resume" : "again"); }
                break;
        }
    }

    void Home()
    {
        if (climb.InRun) Save();
        ShowDemo();
        Go(Screen.Title, "play");
    }

    void Simulate(float dt)
    {
        if (screen == Screen.Paused || (screen is Screen.Settings && behind == Screen.Paused)) return;
        if (screen == Screen.Play && ready > 0)
        {
            int count = (int)Ceiling(ready * 2);
            ready -= dt;
            if (ready > 0 && (int)Ceiling(ready * 2) != count) audio.Play("tick");
            return;
        }
        var game = stage.Game;
        // Dying plays out in slow motion for a moment.
        slow = game.S.Phase == Phase.Splash && game.S.Age < .22f ? .38f : 1;
        // So does the start of a fall you can still save, which is what makes the save possible.
        if (screen == Screen.Play && game.S.Phase == Phase.Fall && game.S.Age < .2f && (game.CanClutch(Lane.Left) || game.CanClutch(Lane.Right)))
        {
            slow = .65f;
            if ((me.Seen & 1ul << 20) == 0) { me.Seen |= 1ul << 20; (hint, hintAge) = ("Falling? Press a side to grab a ledge!", 0); }
        }
        if (stage.Hold > 0) { stage.Hold -= dt; return; }
        accumulator += dt * slow;
        while (accumulator >= Climb.Tick)
        {
            accumulator -= Climb.Tick;
            stage.Remember();
#if BROWSER
            bool think = game.S.Ticks % 5 == 0;
#else
            const bool think = true;
#endif
            if (game == demo && think)
            {
                if (Rehearsing) Meter.Skip(pilot); else pilot.Think();
            }
            game.Update();
            stage.Step();
            if (happened.Count > 0)
            {
                foreach (var h in happened) Happen(h);
                happened.Clear();
            }
            if (stage.Hold > 0) break;
        }
        if (game == demo && (demo.S.Phase is Phase.Splash or Phase.Over || demo.Time > 26)) ShowDemo();
        if (screen != Screen.Play || !climb.InRun) return;
        if ((featWait -= dt) < 0) { featWait = .3f; Award(climb.S); }
        LookAhead();
    }

    void Happen(Happening h)
    {
        stage.React(h);
        audio.React(h, climb);
        switch (h.Kind)
        {
            case Ev.Biome: Announce(stage.Game.Map.NameAt(stage.Game.Map.Zones[h.Value].Start).ToUpperInvariant(), $"Floor {stage.Game.Map.Zones[h.Value].Start}"); break;
            case Ev.Surge: Announce("LAVA SURGE", "Climb!"); break;
            case Ev.Beaten: me.Serpents++; Announce("GULP GIVES UP", $"+{h.Value} carrots"); break;
            case Ev.Surface:
                me.Surfaced = true;
                if (!me.Skins.Contains(7)) { me.Skins.Add(7); toasts.Enqueue(("Goldie joined the burrow", "You made it out", 0)); }
                Announce("YOU MADE IT OUT", "Now see how high the sky goes");
                break;
            case Ev.Death: Bank(true); break;
            case Ev.Over:
                audio.Play(last.Best && last.Floor > 0 ? "best" : "result", .9f);
                Go(Screen.Results, "again");
                break;
        }
    }

    /// <summary>The first time something new comes into view, say what it does. Once, ever.</summary>
    void LookAhead()
    {
        // Only worth another look when the view has moved on.
        if (hintAge < 3.2f || climb.S.Highest == looked) return;
        for (int row = climb.S.Highest + 1; row <= climb.S.Highest + 3; row++)
        {
            if (climb.S.At(row) is not { } f) continue;
            foreach (var (bit, text) in Topics(f))
            {
                if ((me.Seen & 1ul << bit) != 0) continue;
                me.Seen |= 1ul << bit;
                (hint, hintAge) = (text, 0);
                looked = -1;
                return;
            }
        }
        looked = climb.S.Highest;
        if (climb.S.Highest is >= 4 && (me.Seen & 1) == 0) { me.Seen |= 1; (hint, hintAge) = ("Ledges crumble under you. Keep moving!", 0); }
    }

    IEnumerable<(int, string)> Topics(Floor f)
    {
        foreach (var kind in new[] { f.Left, f.Right })
            switch (kind)
            {
                case Kind.Brittle: yield return (1, "Brittle ledges break twice as fast"); break;
                case Kind.Spring: yield return (2, "Mushrooms launch you 3 floors. Steer in the air!"); break;
                case Kind.Spikes: yield return (3, "Spikes twitch before they spring up"); break;
                case Kind.Phase: yield return (4, "Crystal ledges flicker before they vanish"); break;
                case Kind.Glider: yield return (5, "Gliders cross the shaft. Wait, then hop on"); break;
                case Kind.Thorn: yield return (6, "Thorns always hurt. Take the other side"); break;
            }
        switch (f.Foe)
        {
            case Foe.Bat: yield return (8, "Bats sweep side to side. Pass behind them"); break;
            case Foe.Ghost: yield return (9, "Ghosts swap sides. Faded ones can't hurt you"); break;
            case Foe.Spider: yield return (10, "Spiders drop into the middle. Time your crossing"); break;
            case Foe.Toad: yield return (11, "Toads puff up before they lash out"); break;
            case Foe.Icicle: yield return (12, "Shaking icicles fall. Don't linger below"); break;
            case Foe.Wheel: yield return (13, "Firewheels guard the middle. Slip past"); break;
        }
        foreach (var item in new[] { f.LeftItem, f.RightItem })
            switch (item)
            {
                case Item.Bubble: yield return (16, "Bubble: blocks one hit, even lava"); break;
                case Item.Rocket: yield return (17, "Rocket: smash through everything"); break;
                case Item.Frost: yield return (18, "Freeze: stops the lava for a while"); break;
                case Item.Magnet: yield return (19, "Magnet: pulls in nearby carrots"); break;
            }
        if (climb.Map.InLair(f.Row)) yield return (20, "Gulp bites where the floor glows red!");
    }

    void Tune(float dt)
    {
        var s = climb.S;
        bool play = screen is Screen.Play or Screen.Paused;
        int area = play || screen == Screen.Results ? climb.Map.MoodAt(s.Highest) : 0;
        // The song keeps playing under the pause menu's settings so volume changes can be heard.
        bool still = screen == Screen.Paused;
        float mood = screen switch { Screen.Play => s.Phase == Phase.Splash ? .25f : 1, Screen.Results => .4f, _ => .62f };
        float speed = s.Phase == Phase.Splash && play ? .45f : play && (climb.Surging || s.Bite != Bite.Away) ? 1.05f : 1;
        music.Update(area, mood, speed, still, dt);
        audio.Update(climb, screen == Screen.Play && climb.InRun, dt);
    }

#if !BROWSER
    void Pace(float dt)
    {
        // Let vsync lead. Only cap frames ourselves when a driver ignores it, or nobody is watching.
        int rate = Math.Max(60, GetMonitorRefreshRate(GetCurrentMonitor()));
        fastFrames = dt < .6f / rate ? fastFrames + dt : 0;
        int want = !IsWindowFocused() ? 20 : screen == Screen.Paused ? 40 : fastFrames > .4f || target == rate ? rate : 0;
        if (want == target) return;
        SetTargetFPS(target = want);
    }
#endif

    // ----- In play -----

    void Hud()
    {
        var s = climb.S;
        if (screen == Screen.Play && s.Phase is Phase.Splash or Phase.Over) return;
        if (screen == Screen.Play && ready > 0)
        {
            float beat = ready * 2 % 1;
            kit.Number((int)Ceiling(ready * 2), 160, 250, 96 + 40 * beat * beat, Fade(Kit.Gold, Min(1, beat * 3)), outline: 4);
        }
        float pop = s.Phase == Phase.Ready && s.Row == s.Highest ? Exp(-s.Age * 9) : 0;
        kit.Number(s.Highest, 160, 34, 46 + 7 * pop, Color.White, outline: 2.6f);
        if (s.Highest > me.Best && me.Best > 0 && !s.Daily) kit.Text("NEW BEST", 160, 61, 12, Kit.Gold, outline: 1.3f);
        else if (s.Daily) kit.Text("DAILY", 160, 61, 12, Kit.Sky, outline: 1.3f);
        kit.Draw("carrot", new(22, 28), .86f, 14);
        kit.Number(s.Carrots, 35, 27, 21, Color.White, 0, outline: 1.8f);
        int by = climb.Multiplier;
        if (by > 1)
        {
            float beat = 1 + .07f * Sin(clock * 11);
            var hot = by == 2 ? Ui.Orange : by == 3 ? new Color(255, 90, 170, 255) : Kit.Sky;
            kit.Number(by, 24, 53, 21 * beat, hot, .5f, 1.8f, '×');
            kit.Text("FLOW", 38, 53, 11, hot, 0, outline: 1.2f);
        }
        kit.Draw("i_pause", new(298, 27), .85f);

        // Active powers count down as a shrinking ring, blinking at the end.
        float y = 62;
        void Power(int item, int end, float full)
        {
            float left = (end - s.Ticks) * Climb.Tick;
            if (left <= 0 || (left < 1.2f && clock % .24f < .1f)) { if (left > 0) y += 34; return; }
            DrawCircleV(new(298, y), 15.5f, Fade(Kit.Ink, .7f));
            DrawRing(new(298, y), 12.5f, 15.5f, -90, -90 + 360 * Min(1, left / full), 28, Color.White);
            kit.Draw(item == (int)Item.Frost ? "orb5" : "orb6", new(298, y), .62f);
            y += 34;
        }
        Power((int)Item.Frost, s.FrostEnd, 4 + s.Perks[2]);
        Power((int)Item.Magnet, s.MagnetEnd, 8 + 2 * s.Perks[3]);
        if (s.Shield) kit.Draw("orb3", new(298, y), .72f + .03f * Sin(clock * 5));
        if (screen != Screen.Play) return;

        float dt = GetFrameTime();
        bannerAge += dt;
        if (bannerAge < 2.4f)
        {
            float show = Math.Clamp(Min(bannerAge * 5, (2.4f - bannerAge) * 3.5f), 0, 1), slide = (1 - show) * (bannerAge < 1 ? -46 : 46);
            float size = 31;
            while (kit.Measure(banner, size) > 268) size--;
            DrawRectangleGradientH(-20, 134, 180, 58, Fade(Kit.Ink, 0), Fade(Kit.Ink, .72f * show));
            DrawRectangleGradientH(160, 134, 180, 58, Fade(Kit.Ink, .72f * show), Fade(Kit.Ink, 0));
            kit.Text(banner, 160 + slide, 154, size, Fade(climb.Surging && banner.StartsWith("LAVA") ? Kit.Red : Kit.Gold, show), outline: 2);
            kit.Text(under, 160 - slide, 178, 14, Fade(Kit.Cream, show), small: true);
        }
        hintAge += dt;
        if (hintAge < 3.4f)
        {
            float show = Math.Clamp(Min(hintAge * 6, (3.4f - hintAge) * 4), 0, 1), size = 14, w = kit.Measure(hint, size, true), rise = 10 * (1 - show);
            while (w > 220 && size > 11 && size > Kit.Least) w = kit.Measure(hint, --size, true);
            var (above, below) = (hint, "");
            if (w > 236 && hint.IndexOf(' ', hint.Length / 2) is > 0 and var cut)
            {
                (above, below) = (hint[..cut], hint[(cut + 1)..]);
                w = Max(kit.Measure(above, size, true), kit.Measure(below, size, true));
            }
            Ui.Pill(new(160 - w / 2 - 12, 72 - rise, w + 24, below == "" ? 23 : 39), 13, Fade(Kit.Ink, .86f * show));
            kit.Text(above, 160, 83.5f - rise, size, Fade(Kit.Cream, show), small: true);
            if (below != "") kit.Text(below, 160, 99.5f - rise, size, Fade(Kit.Cream, show), small: true);
        }
    }

    void Toast(float dt)
    {
        if (toasts.Count == 0) return;
        var (head, line, reward) = toasts.Peek();
        if (toastAge == 0 && reward > 0) audio.Play("feat", .8f);
        toastAge += dt;
        float full = toasts.Count > 3 ? 1.5f : 2.7f;
        if (toastAge > full) { toasts.Dequeue(); toastAge = 0; return; }
        float show = Math.Clamp(Min(toastAge * 5, (full - toastAge) * 5), 0, 1), away = (1 - show) * (1 - show);
        // Stay clear of the buttons along the bottom of these screens.
        float y = screen is Screen.Title or Screen.Results ? 10 - 64 * away : 508 + 74 * away;
        var box = new Rectangle(38, y, 244, 46);
        ui.Panel(box, .96f);
        kit.Draw(reward > 0 ? "i_feats" : "i_note", new(60, y + 23), .95f);
        kit.Text(head, 80, y + 16, 15, Kit.Gold, 0);
        kit.Text(line, 80, y + 33, 11.5f, Kit.Cream, 0, small: true);
        if (reward == 0) return;
        kit.Number(reward, 254, y + 23, 16, Color.White, 1, 1.2f, '+');
        kit.Draw("carrot", new(266, y + 23), .56f, 14);
    }

    void Purse(float x, float y)
    {
        kit.Draw("carrot", new(x, y), .78f, 14);
        kit.Text(me.Carrots.ToString("N0"), x + 13, y, 19, Color.White, 0, outline: 1.6f);
    }

    // ----- Screens -----

    void Title()
    {
        float ease = 1 - Pow(1 - Math.Clamp(screenAge * 1.6f, 0, 1), 3), bob = Sin(clock * 1.5f) * 3;
        DrawTexturePro(kit.Logo, new(0, 0, kit.Logo.Width, kit.Logo.Height), new(160, 128 + bob - 60 * (1 - ease), 290, 290 * kit.Logo.Height / (float)kit.Logo.Width),
            new(145, 145 * kit.Logo.Height / (float)kit.Logo.Width), Sin(clock * .9f) * 1.2f, Fade(Color.White, ease));
        var perch = new Vector2(160, 334);
        kit.Put("ledge0a", perch + new Vector2(-2, 0), new(.5f, 9f / 38), new(1.7f));
        stage.Rabbit.Sit(perch, me.Skin, Sin(clock * .35f) > -.4f ? 1 : -1, 2.15f, clock);
        if (stage.Bare = Bare) { demo.S.Lava = demo.S.Feet.Y + 172; return; }
        if (leaving)
        {
            // Ask first: the jump keys can land on the exit button by accident.
            ui.Panel(new(62, 366, 196, 122));
            kit.Text("Leave the game?", 160, 392, 19, Kit.Gold, outline: 1.6f);
            kit.Text("Your progress is saved", 160, 413, 12, Kit.Cream, small: true);
            if (ui.Button("stay", new(76, 432, 80, 38), "Stay", null, Ui.Orange, 17)) { leaving = false; ui.Open("play"); }
            if (ui.Button("leave", new(164, 432, 80, 38), "Quit", null, Ui.Violet, 17)) quit = true;
            return;
        }
        bool saved = climb.InRun;
        if (ui.Button("play", new(66, 364, 188, 52), saved ? "CONTINUE" : "CLIMB", "play", Ui.Orange, 27, note: saved ? $"Floor {climb.S.Highest}" : null)) { if (saved) Resume(); else Start(false); }
        if (saved)
        {
            if (ui.Button("new", new(66, 430, 91, 32), "New climb", null, Ui.Violet, 14)) Start(false);
            if (ui.Button("daily", new(163, 430, 91, 32), "Daily", "daily", Ui.Violet, 14)) Open(Screen.Daily, "start");
        }
        else if (ui.Button("daily", new(66, 430, 188, 32), $"Daily: {Courses.All[Courses.On(DateTime.UtcNow)].Name}", "daily", Ui.Violet, 14)) Open(Screen.Daily, "start");
        if (ui.Button("burrow", new(42, 478, 72, 44), "Burrow", null, Ui.Green, 15)) Open(Screen.Burrow, "back");
        if (ui.Button("feats", new(124, 478, 72, 44), "Feats", null, Ui.Violet, 15)) Open(Screen.Feats, "back");
        if (ui.Button("settings", new(206, 478, 72, 44), "Settings", null, Ui.Violet, 14)) Open(Screen.Settings, "music+");
#if !BROWSER
        if (ui.Button("quit", new(284, 12, 26, 24), "", "exit", Ui.Grey)) Leave(true);
#endif
        Purse(24, 26);
        if (me.Best > 0) kit.Text($"Best climb: floor {me.Best}", 160, 546, 14, Kit.Cream, small: true, outline: 1);
    }

    void Leave(bool ask) { leaving = ask; ui.Open(ask ? "stay" : "play"); }

    /// <summary>Close at the next frame, saving on the way out.</summary>
    public void Close() => quit = true;

    void Open(Screen next, string first) { behind = screen; Go(next, first); }

    void Heading(string text)
    {
        ui.Panel(new(18, 18, 284, 532));
        kit.Text(text, 160, 46, 30, Kit.Gold, outline: 2);
        if (ui.Button("back", new(30, 32, 32, 28), "", "back", Ui.Grey)) { Save(); Go(behind, behind == Screen.Title ? "play" : behind == Screen.Paused ? "resume" : "again"); }
    }

    void PauseMenu()
    {
        ui.Panel(new(54, 150, 212, 268));
        kit.Text("PAUSED", 160, 184, 32, Kit.Gold, outline: 2);
        kit.Text($"{climb.Map.NameAt(climb.S.Highest)}, floor {climb.S.Highest}", 160, 212, 13, Kit.Cream, small: true);
        if (ui.Button("resume", new(76, 232, 168, 44), "RESUME", "play", Ui.Orange, 21)) Resume();
        if (ui.Button("restart", new(76, 288, 168, 32), "Start over", "again", Ui.Violet, 15)) { Start(climb.S.Daily); return; }
        if (ui.Button("settings", new(76, 330, 168, 32), "Settings", "gear", Ui.Violet, 15)) { Open(Screen.Settings, "music+"); return; }
        if (ui.Button("home", new(76, 372, 168, 32), "Save and quit", "home", Ui.Violet, 15)) Home();
    }

    void Results()
    {
        float t = screenAge, ease = 1 - Pow(1 - Math.Clamp(t * 2.4f, 0, 1), 3), lift = 40 * (1 - ease);
        ui.Panel(new(34, 74 + lift, 252, 356));
        var map = Courses.All[last.Map];
        kit.Text(last.Best && last.Floor > 0 ? "NEW BEST!" : last.Daily ? "DAILY CLIMB" : "COOKED!", 160, 104 + lift, 32 + (last.Best ? 2 * Sin(clock * 7) : 0), last.Best ? Kit.Gold : Kit.Red, outline: 2.2f);
        int shown = (int)Round(last.Floor * (1 - Pow(1 - Math.Clamp((t - .15f) * 1.5f, 0, 1), 3)));
        kit.Text("FLOOR", 160, 137 + lift, 13, Kit.Cream);
        kit.Text(shown.ToString(), 160, 172 + lift, 68, Color.White, outline: 3);
        kit.Text(last.Daily ? $"{map.Name}, {map.NameAt(last.Floor)}" : map.NameAt(last.Floor), 160, 210 + lift, 15, Kit.Cream, small: true);
        // The tower in miniature: where you got to, and what is left.
        Hills(map, new(58, 228 + lift, 204, 46), last.Floor, last.OldBest);
        void Stat(float x, float y, string label, string value)
        {
            kit.Text(value, x, y + lift, 20, Color.White, outline: 1.4f);
            kit.Text(label, x, y + 17 + lift, 11, Fade(Kit.Cream, .75f), small: true);
        }
        Stat(76, 303, "Best flow", last.Flow.ToString());
        Stat(132, 303, "Smashed", last.Smashed.ToString());
        Stat(188, 303, "Time", $"{(int)last.Seconds / 60}:{(int)last.Seconds % 60:00}");
        Stat(244, 303, "Best", Math.Max(last.OldBest, last.Best ? last.Floor : 0).ToString());
        string haul = $"+{(int)(last.Carrots * Math.Clamp((t - .5f) * 1.6f, 0, 1))}";
        float left = 160 - (kit.Measure($"+{last.Carrots}", 25) + 30) / 2;
        kit.Draw("carrot", new(left + 11, 353 + lift), .95f, 14);
        kit.Text(haul, left + 30, 352 + lift, 25, Kit.Gold, 0, outline: 1.8f);
        var next = map.Zones.FirstOrDefault(z => z.Start > last.Floor);
        string line = !last.Best && last.OldBest - last.Floor is > 0 and <= 15 and var short_ ? $"Only {short_} from your best!"
            : next.Start == 0 ? "The sky has no ceiling." : $"{next.Start - last.Floor} more to {map.NameAt(next.Start)}";
        kit.Text(line, 160, 385 + lift, 14, Kit.Cream, small: true);
        int want = me.Feats.Count < Feats.All.Length ? Array.FindIndex(Feats.All, f => !me.Feats.Contains(f.Id)) : -1;
        if (want >= 0) kit.Text($"Next feat: {Feats.All[want].Task}", 160, 407 + lift, 11.5f, Fade(Kit.Cream, .65f), small: true);
        if (t < .25f) return;
        if (ui.Button("again", new(58, 446, 204, 46), "AGAIN", "again", Ui.Orange, 25) && t > .35f) Again();
        if (toasts.Count > 0) return;
        if (ui.Button("burrow", new(58, 507, 97, 34), "Burrow", "shop", Ui.Green, 15)) { Open(Screen.Burrow, "back"); return; }
        if (ui.Button("home", new(165, 507, 97, 34), "Menu", "home", Ui.Violet, 15)) Home();
    }

    static readonly Color[] AreaColors = [new(92, 130, 214, 255), new(158, 96, 220, 255), new(54, 176, 150, 255), new(150, 208, 244, 255), new(222, 94, 50, 255), new(255, 224, 150, 255)];

    void Hills(Course map, Rectangle r, int floor, int best, bool pins = true)
    {
        // Hills of each area, drawn to scale against the surface at floor 300.
        float X(float row) => r.X + r.Width * Min(1, row / 330f);
        float Height(float x) => 9 + 21 * (x - r.X) / r.Width + 3 * Sin(x * .16f) + 2 * Sin(x * .41f);
        for (float x = r.X; x < r.X + r.Width; x += 3)
        {
            float row = (x - r.X) / r.Width * 330;
            float h = Height(x);
            var c = AreaColors[map.AreaAt((int)row)];
            DrawRectangleRec(new(x, r.Y + r.Height - h, 2.4f, h), row <= floor ? c : Fade(c, .25f));
        }
        void Pin(int row, string icon, Color c, float lift)
        {
            float x = X(row);
            kit.Tint(icon, new(x, r.Y + r.Height - Height(x) - lift), icon == "i_flag" ? .62f : .5f, c);
        }
        if (!pins) return;
        if (best > 0) Pin(best, "i_flag", Kit.Gold, 7);
        float mx = X(floor);
        stage.Rabbit.Sit(new(mx, r.Y + r.Height - Height(mx)), me.Skin, 1, .5f, clock);
    }

    void BurrowMenu()
    {
        Heading("BURROW");
        Purse(236, 47);
        kit.Text("RABBITS", 34, 84, 14, Kit.Cream, 0);
        for (int i = 0; i < 8; i++)
        {
            var (name, price, line) = Burrow.Skins[i];
            var box = new Rectangle(31 + i % 4 * 65.5f, 96 + i / 4 * 90, 60, 80);
            bool owned = me.Skins.Contains(i), worn = me.Skin == i, can = price >= 0 && me.Carrots >= price;
            bool hit = ui.Area($"skin{i}", box, out float warm);
            ui.Block(box, worn ? Ui.Orange : owned ? Ui.Violet : new(62, 48, 92, 255), warm, 11);
            stage.Rabbit.Sit(new(box.X + 28, box.Y + 47), i, 1, .92f, clock + i, owned ? 1 : .55f);
            kit.Text(name, box.X + 30, box.Y + 57, name.Length > 7 ? 11 : 12.5f, Color.White, outline: 1);
            if (worn) kit.Text("Wearing", box.X + 30, box.Y + 70, 10, Kit.Cream, small: true);
            else if (owned) kit.Text("Wear", box.X + 30, box.Y + 70, 10, Kit.Cream, small: true);
            else if (price < 0) kit.Draw("i_lock", new(box.X + 30, box.Y + 70), .5f);
            else { kit.Draw("carrot", new(box.X + 19, box.Y + 70), .36f, 14); kit.Text(price.ToString(), box.X + 26, box.Y + 70, 11.5f, can ? Kit.Gold : new(200, 150, 160, 255), 0); }
            if (warm > .5f) kit.Text(line, 160, 289, 13, Kit.Cream, small: true);
            if (!hit) continue;
            if (owned) { me.Skin = i; audio.Play("ok"); }
            else if (can) { me.Carrots -= price; me.Skins.Add(i); me.Skin = i; audio.Play("buy"); }
            else audio.Play("deny");
            Apply();
            Save();
        }
        kit.Text("POWER-UPS", 34, 312, 14, Kit.Cream, 0);
        for (int i = 0; i < 4; i++)
        {
            var (name, item, levels) = Burrow.Perks[i];
            float y = 324 + i * 55;
            int level = me.Perks[i], price = Burrow.Price(i, level);
            Ui.Pill(new(30, y, 260, 48), 11, new(48, 34, 76, 255));
            kit.Draw($"orb{(int)item}", new(54, y + 24), .92f);
            kit.Text(name, 76, y + 14, 16, Color.White, 0, outline: 1.2f);
            if (i > 0) for (int k = 0; k < 3; k++) kit.Tint("star", new(142 + k * 13, y + 14), .55f, k < level ? Kit.Gold : Fade(Color.White, .22f));
            // Show what the next upgrade gives you.
            kit.Text(levels[level], 76, y + 32, 10.5f, Fade(Kit.Cream, .85f), 0, small: true);
            if (level >= 3) { kit.Draw("i_check", new(265, y + 24), .8f); continue; }
            if (!ui.Button($"perk{i}", new(230, y + 6, 52, 17), price.ToString(), null, me.Carrots >= price ? Ui.Green : Ui.Grey, 13)) continue;
            audio.Play(Burrow.Buy(me, i) ? "buy" : "deny");
            Save();
        }
    }

    /// <summary>Today's map, and the ones the rest of the week brings.</summary>
    void DailyMenu()
    {
        Heading("DAILY MAP");
        var now = DateTime.UtcNow;
        int today = Courses.On(now);
        var map = Courses.All[today];
        Ui.Pill(new(30, 74, 260, 186), 14, new(56, 38, 92, 255));
        kit.Text(map.Name, 160, 97, 23, Kit.Gold, outline: 1.8f);
        kit.Text(map.Twist, 160, 118, 12, Kit.Cream, small: true);
        Hills(map, new(46, 132, 228, 40), Tower.Surface + 30, 0, false);
        bool tried = me.DailyDay == Date(now) && me.DailyBest > 0;
        kit.Text(tried ? $"Your best today: floor {me.DailyBest}" : "Same tower for everyone, no upgrades", 160, 187, 12.5f, tried ? Color.White : Fade(Kit.Cream, .8f), small: true);
        bool resume = climb.InRun && climb.S.Daily && climb.S.Day == Date(now);
        if (ui.Button("start", new(76, 203, 168, 40), resume ? "CONTINUE" : "CLIMB", "play", Ui.Orange, 21)) { if (resume) Resume(); else Start(true); return; }
        if (climb.InRun && !resume) kit.Text($"This ends your climb on floor {climb.S.Highest}", 160, 255, 10.5f, Kit.Red, small: true);
        var left = now.Date.AddDays(1) - now;
        kit.Text("COMING UP", 34, 276, 12, Kit.Cream, 0);
        kit.Text(left.Hours > 0 ? $"Next map in {left.Hours}h {left.Minutes}m" : $"Next map in {left.Minutes + 1}m", 286, 276, 11, Fade(Kit.Cream, .75f), 1, small: true);
        for (int i = 1; i < 7; i++)
        {
            var day = now.AddDays(i);
            int id = Courses.On(day);
            float y = 250 + i * 40;
            Ui.Pill(new(30, y, 260, 36), 9, new(44, 32, 68, 255));
            kit.Text(i == 1 ? "Tomorrow" : day.DayOfWeek.ToString(), 40, y + 11, 11, Fade(Kit.Cream, .7f), 0, small: true);
            kit.Text(Courses.All[id].Name, 40, y + 25, 13.5f, Color.White, 0);
            Hills(Courses.All[id], new(188, y + 3, 62, 30), Tower.Surface + 30, 0, false);
            if (me.MapBest[id] > 0) kit.Text(me.MapBest[id].ToString(), 282, y + 18, 13, Kit.Gold, 1);
        }
    }

    void FeatMenu()
    {
        Heading("FEATS");
        kit.Text($"{me.Feats.Count} of {Feats.All.Length}", 272, 47, 13, Kit.Cream, 1, small: true);
        for (int i = 0; i < Feats.All.Length; i++)
        {
            var feat = Feats.All[i];
            bool done = me.Feats.Contains(feat.Id);
            float y = 72 + i * 31.4f;
            Ui.Pill(new(28, y, 264, 28), 8, done ? new Color(84, 60, 130, 255) : new(44, 32, 68, 255));
            kit.Tint(done ? "i_feats" : "i_lock", new(43, y + 14), .62f, done ? Kit.Gold : Fade(Color.White, .35f));
            kit.Text(feat.Name, 58, y + 9.5f, 13, done ? Kit.Gold : Color.White, 0);
            kit.Text(feat.Task, 58, y + 21, 10.5f, Fade(Kit.Cream, .8f), 0, small: true);
            if (done) { kit.Draw("i_check", new(276, y + 14), .55f); continue; }
            kit.Text($"{feat.Reward}", 270, y + 10, 12, Kit.Gold, 1);
            kit.Draw("carrot", new(278, y + 10), .34f, 14);
            kit.Text($"{Math.Min(feat.Goal, feat.Progress(me, climb.InRun ? climb.S : null))}/{feat.Goal}", 284, y + 21, 10, Fade(Kit.Cream, .65f), 1, small: true);
        }
    }

    void SettingsMenu()
    {
        Heading("SETTINGS");
        float y = 84;
        void Row(string label) { Ui.Pill(new(30, y, 260, 44), 11, new(48, 34, 76, 255)); kit.Text(label, 44, y + 22, 15, Color.White, 0); }
        int Dial(string id, string label, string value, bool spread = false)
        {
            Row(label);
            int turn = 0;
            if (ui.Button(id + "-", new(spread ? 142 : 172, y + 8, 28, 26), "–", null, Ui.Violet, 18)) turn = -1;
            if (ui.Button(id + "+", new(252, y + 8, 28, 26), "+", null, Ui.Violet, 18)) turn = 1;
            kit.Text(value, spread ? 211 : 226, y + 21, 15, Kit.Gold);
            y += 51;
            return turn;
        }
        bool Toggle(string id, string label, bool on)
        {
            Row(label);
            bool hit = ui.Button(id, new(218, y + 8, 62, 26), on ? "On" : "Off", null, on ? Ui.Green : Ui.Grey, 15);
            y += 51;
            return hit;
        }
        int change = Dial("music", "Music", me.Music.ToString());
        if (change != 0) { me.Music = Math.Clamp(me.Music + change, 0, 10); me.Muted = false; }
        int sounds = Dial("sounds", "Sounds", me.Sounds.ToString());
        if (sounds != 0) { me.Sounds = Math.Clamp(me.Sounds + sounds, 0, 10); me.Muted = false; }
        int song = Dial("song", "Song", music.Name, true);
        if (song != 0) music.Next(song);
        int shake = Dial("shake", "Screen shake", me.Shake switch { 0 => "Off", 1 => "Half", _ => "Full" });
        if (shake != 0) me.Shake = Math.Clamp(me.Shake + shake, 0, 2);
        int detail = Dial("detail", "Graphics", me.Detail switch { 0 => "Low", 1 => "Medium", _ => "High" });
        if (detail != 0) me.Detail = Math.Clamp(me.Detail + detail, 0, 2);
        bool mute = Toggle("mute", "Mute everything", me.Muted), full = false;
        if (mute) me.Muted = !me.Muted;
#if !BROWSER
        full = Toggle("full", "Fullscreen", me.Fullscreen);
        if (full) { me.Fullscreen = !me.Fullscreen; ToggleBorderlessWindowed(); }
#endif
        if (change != 0 || sounds != 0 || song != 0 || shake != 0 || detail != 0 || mute || full) { Apply(); Save(); }
        kit.Text("A / D or arrows jump.  W straight up.  S drop down.", 160, 466, 11.5f, Kit.Cream, small: true);
        kit.Text("P pause.  M mute.  B next song.  Gamepads work too.", 160, 484, 11.5f, Kit.Cream, small: true);
        kit.Text("Fonts: Lilita One and Outfit, SIL OFL.  Built with raylib.", 160, 524, 10, Fade(Kit.Cream, .55f), small: true);
    }

    public void Dispose()
    {
        Save();
        stage.Dispose();
        audio.Dispose();
        music.Dispose();
        kit.Dispose();
    }

    // ----- Automated captures (--shot) -----

    /// <summary>Let the bot play a real run from a chosen floor, for screenshots and frame timing.</summary>
    public void Rehearse(int row, uint seed, Screen show, int detail = 2, int map = 0)
    {
        stage.Detail = me.Detail = detail;
        Rehearsing = true;
        stage.Seed((int)seed);
        me.Seen = show == Screen.Play ? me.Seen : ulong.MaxValue;
        if (show is Screen.Play or Screen.Paused)
        {
            climb.Start(seed, map: map);
            if (row > 0) climb.Warp(row);
            Enter();
            demo = climb;
            pilot = new(climb);
            if (show == Screen.Paused) Pause();
        }
        else if (show == Screen.Results) { last = new(row, 143, 31, 6, 96, row > me.Best, map > 0, me.Best, map); Go(Screen.Results, "again"); }
        else if (show != Screen.Title) Open(show, "back");
    }
}
