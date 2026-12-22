using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static System.MathF;

/// <summary>Turns the state of a climb into a picture, and the things that happen in it into spectacle.</summary>
sealed class Stage : IDisposable
{
    readonly record struct Look(Color Ambient, Color Deep, Color Glow, Color Accent, Color Chip);
    static readonly Look[] Looks =
    [
        new(new(166, 170, 188, 255), new(11, 13, 32, 255), new(90, 140, 255, 255), new(190, 255, 130, 255), new(120, 200, 110, 255)),
        new(new(170, 156, 188, 255), new(18, 8, 36, 255), new(190, 110, 255, 255), new(150, 245, 255, 255), new(190, 140, 240, 255)),
        new(new(156, 172, 168, 255), new(5, 22, 26, 255), new(60, 230, 190, 255), new(255, 150, 210, 255), new(110, 210, 180, 255)),
        new(new(156, 168, 186, 255), new(11, 28, 56, 255), new(150, 215, 255, 255), new(240, 250, 255, 255), new(225, 245, 255, 255)),
        new(new(182, 152, 144, 255), new(16, 6, 10, 255), new(255, 120, 40, 255), new(255, 190, 80, 255), new(170, 100, 90, 255)),
        new(new(166, 164, 190, 255), new(23, 22, 64, 255), new(150, 140, 255, 255), new(255, 240, 180, 255), new(220, 205, 215, 255))
    ];
    static readonly Color Fire = new(255, 130, 40, 255);

    readonly Kit kit;
    readonly Lens lens = new();
    readonly Art art;
    readonly Bunny bunny;
    readonly Sparks sparks;
    readonly Texture2D[] walls = new Texture2D[6], backs = new Texture2D[6], mids = new Texture2D[6];
    readonly List<(string Text, int Value, Vector2 At, float Age, float Size, Color Color)> notes = [];
    readonly List<(Vector2 At, float Strength)> embers = [];
    float trauma, punch, frost, hurt, time, drip, wallBump;
    int landedRow = -1;
    float landedAge = 1;
    Vector2 previousFeet;
    float previousCamera, previousLava;

    public Climb Game = new();
    public int Skin, Best;
    public float Shake = 1;
    /// <summary>2 full, 1 without bloom, 0 for slow machines.</summary>
    public int Detail = 2;
    bool Lit => Detail > 0;
    /// <summary>How much of the scene shows behind a menu.</summary>
    public float Dim = 1;
    /// <summary>Only the scenery and its monsters, for cover pictures.</summary>
    public bool Bare;
    /// <summary>Seconds the action should pause for, so big hits land.</summary>
    public float Hold;
    public float Scale { get; private set; } = 1;
    public Bunny Rabbit => bunny;
    public void Seed(int seed) => sparks.Seed(seed);

    public Stage(Kit kit)
    {
        this.kit = kit;
        art = new(kit);
        bunny = new(kit);
        sparks = new(kit);
        for (int i = 0; i < 6; i++)
        {
            walls[i] = Kit.Surface($"wall{i}", true);
            backs[i] = Kit.Surface($"back{i}", true);
            mids[i] = Kit.Surface($"mid{i}", true);
        }
    }

    public void Begin(Climb game)
    {
        Game = game;
        bunny.Reset();
        sparks.Clear();
        notes.Clear();
        trauma = punch = hurt = Hold = 0;
        landedRow = -1;
        Remember();
    }

    /// <summary>Call before each simulation step. Drawing blends between steps at any refresh rate.</summary>
    public void Remember() => (previousFeet, previousCamera, previousLava) = (Game.S.Feet, Game.S.Camera, Game.S.Lava);
    public void Step() => bunny.Step(Game.S);

    void Note(string text, Vector2 at, float size, Color color) => notes.Add((text, 0, at, 0, size, color));
    void Note(int amount, Vector2 at, float size, Color color) => notes.Add(("", amount, at, 0, size, color));

    public void React(Happening h)
    {
        var look = Looks[Game.Map.AreaAt(Math.Max(0, Game.S.Highest))];
        var at = h.At;
        switch (h.Kind)
        {
            case Ev.Jump:
                sparks.Puff(at, 3, 40, Fade(look.Chip, .4f));
                break;
            case Ev.Reach:
                sparks.Ring(at - new Vector2(0, 10), 6, 44, .28f, Color.White);
                sparks.Burst("star", at, 7, 150, .4f, .4f, Kit.Gold, true, 0);
                break;
            case Ev.Clutch:
                sparks.Burst("star", at, 14, 210, .55f, .55f, Kit.Gold, true, 0);
                sparks.Ring(at, 8, 70, .35f, Kit.Gold);
                trauma = Max(trauma, .2f);
                Note("CLUTCH!", at - new Vector2(0, 26), 24, Kit.Gold);
                break;
            case Ev.Land:
                landedRow = (int)Round((Climb.Ground - at.Y) / Climb.Step);
                landedAge = 0;
                sparks.Puff(at, 5, 90, Fade(look.Chip, .5f));
                sparks.Burst("chip", at, 4, 90, .45f, .34f, look.Chip);
                trauma = Max(trauma, .1f);
                break;
            case Ev.Break:
                int row = h.Value >> 4 & 0xFFFFFF;
                bool right = (h.Value & 1 << 30) != 0;
                var kind = (Kind)(h.Value & 15);
                sparks.Shatter(LedgeName(row, kind), new(at.X - 47.5f, at.Y - 9), 6, right, default);
                sparks.Puff(at + new Vector2(0, 8), 5, 110, Fade(look.Chip, .35f));
                break;
            case Ev.Spring:
                sparks.Burst("petal", at, 16, 210, .8f, .7f, new(255, 150, 190, 255), gravity: 300);
                sparks.Ring(at, 8, 60, .35f, new(255, 170, 200, 255));
                trauma = Max(trauma, .22f);
                break;
            case Ev.Carrot or Ev.Gold:
                var c = h.Kind == Ev.Gold ? Kit.Gold : new Color(255, 170, 70, 255);
                sparks.Burst("star", at, h.Kind == Ev.Gold ? 14 : 6, 130, .5f, .4f, c, true, 60);
                sparks.Ring(at, 5, 28, .25f, c);
                Note(h.Value, at - new Vector2(0, 30), h.Kind == Ev.Gold ? 22 : 15, c);
                break;
            case Ev.Power:
                sparks.Burst("star", at, 18, 220, .7f, .55f, Kit.Sky, true, 0);
                sparks.Ring(at, 8, 90, .4f, Kit.Sky);
                punch = .05f;
                Note((Item)h.Value switch { Item.Bubble => "BUBBLE!", Item.Rocket => "ROCKET!", Item.Frost => "FREEZE!", _ => "MAGNET!" }, at - new Vector2(0, 18), 24, Color.White);
                if ((Item)h.Value == Item.Frost) sparks.Burst("dot", new(160, Game.S.Lava), 40, 260, .9f, .16f, Kit.Sky, true, 200);
                break;
            case Ev.Hit:
                trauma = .75f;
                hurt = 1;
                Hold = .07f;
                sparks.Burst("star", at, 12, 260, .5f, .6f, Kit.Red, true, 0);
                sparks.Burst("chip", at, 12, 240, .7f, .5f, Color.White);
                break;
            case Ev.Pop:
                trauma = .5f;
                Hold = .05f;
                sparks.Burst("dot", at, 26, 260, .6f, .16f, Kit.Sky, true, 160);
                sparks.Ring(at, 18, 110, .4f, Kit.Sky);
                Note("POP!", at - new Vector2(0, 20), 22, Kit.Sky);
                break;
            case Ev.Smash:
                trauma = Max(trauma, .5f);
                Hold = .025f;
                sparks.Burst("star", at, 14, 330, .5f, .7f, Kit.Gold, true, 0);
                sparks.Burst("chip", at, 10, 300, .7f, .6f, new(210, 120, 220, 255));
                Note(h.Value, at, 20, Kit.Gold);
                break;
            case Ev.Crack:
                sparks.Burst("chip", at, 5, 60, .5f, .3f, Looks[3].Chip);
                break;
            case Ev.Shatter:
                sparks.Burst("chip", at, 14, 210, .6f, .5f, Looks[3].Chip);
                break;
            case Ev.Warn:
                trauma = Max(trauma, .3f);
                break;
            case Ev.Strike:
                trauma = Max(trauma, .6f);
                sparks.Burst("chip", at, 16, 280, .8f, .8f, look.Chip);
                sparks.Puff(at, 8, 160, Fade(look.Chip, .6f));
                break;
            case Ev.Flow:
                sparks.Ring(at, 10, 100, .4f, Kit.Gold);
                Note($"FLOW ×{h.Value}", at - new Vector2(0, 34), 25, Kit.Gold);
                break;
            case Ev.Close:
                Note("CLOSE!", at - new Vector2(0, 30), 23, new(255, 150, 90, 255));
                break;
            case Ev.Surge:
                trauma = 1;
                break;
            case Ev.Death:
                trauma = 1;
                hurt = .6f;
                Hold = .12f;
                sparks.Burst("glow", at, 40, 420, .9f, .8f, Fire, true, 700, .9f);
                sparks.Burst("dot", at, 30, 380, .9f, .14f, Kit.Gold, true, 700, 1);
                sparks.Ring(at, 10, 160, .5f, Fire);
                break;
            case Ev.Beaten:
                trauma = .8f;
                for (int i = 0; i < 26; i++) sparks.Burst("carrot", at - new Vector2(0, 40), 1, 330, 1.2f, .7f, Color.White, gravity: 600);
                break;
            case Ev.Surface:
                for (int i = 0; i < 6; i++) Firework(at + new Vector2((i - 2.5f) * 50, -70 - i % 3 * 60), i);
                break;
        }
    }

    public void Firework(Vector2 at, int i)
    {
        Color[] party = [Kit.Gold, Kit.Red, Kit.Sky, new(150, 255, 140, 255)];
        var c = party[Math.Abs(i) % party.Length];
        sparks.Burst("star", at, 24, 260, 1.1f, .6f, c, true, 150, 0);
        sparks.Ring(at, 4, 90, .5f, c);
    }

    string LedgeName(int row, Kind kind) => kind switch
    {
        Kind.Brittle => "brittle",
        Kind.Phase => "phase",
        Kind.Spring => "spring",
        Kind.Glider => "glider",
        _ => $"ledge{Game.Map.AreaAt(row)}{(row % 2 == 0 ? "a" : "b")}"
    };

    // ----- Frame -----

    float left, right, top, bottom, camera, lavaY;

    /// <param name="alpha">How far we are between the last two simulation steps.</param>
    public void Draw(int width, int height, float alpha, float dt, bool frozen)
    {
        if (!frozen) Animate(dt);
        (width, height) = lens.Fit(width, height, Detail);
        var s = Game.S;
        camera = previousCamera + (s.Camera - previousCamera) * alpha;
        lavaY = previousLava + (s.Lava - previousLava) * alpha;
        var feet = Vector2.Lerp(previousFeet, s.Feet, alpha);
        Scale = Min(width / 320f, height / 568f);
        float shake = trauma * trauma * 9 * Shake, zoom = Scale * (1 + punch + trauma * trauma * .02f * Shake);
        var view = new Camera2D
        {
            Offset = new Vector2(width, height) / 2 + new Vector2(Sin(time * 71) + Sin(time * 43), Sin(time * 83) + Cos(time * 57)) * shake * .5f * Scale,
            Target = new(160, camera + 284),
            Rotation = Sin(time * 39) * trauma * trauma * 1.1f * Shake,
            Zoom = zoom
        };
        float hw = width / zoom / 2 + 24, hh = height / zoom / 2 + 24;
        (left, right, top, bottom) = (160 - hw, 160 + hw, camera + 284 - hh, camera + 284 + hh);

        lens.Frost = frost;
        lens.Hurt = hurt * Shake;
        lens.Dim = Dim;
        Rlgl.DisableBackfaceCulling();
        lens.BeginScene();
        BeginMode2D(view);
        World(feet);
        EndMode2D();
        var quarter = view;
        quarter.Offset /= 4;
        quarter.Zoom /= 4;
        int biome = Game.Map.AreaAt(s.Highest);
        int zone = Game.Map.ZoneAt(s.Highest), before = Game.Map.Zones[Math.Max(0, zone - 1)].Area;
        float into = zone == 0 ? 1 : Math.Clamp((s.Highest - Game.Map.Zones[zone].Start) / 5f, 0, 1);
        var ambient = Lit ? Kit.Mix(Looks[before].Ambient, Looks[biome].Ambient, into) : new(170, 170, 176, 255);
        // Without lights there is nothing to see by, so low graphics only dims.
        if (Game.Map.Rule == Rule.Dark) ambient = Kit.Mix(ambient, new(14, 12, 30, 255), Lit ? .8f : .35f);
        lens.BeginLights(ambient);
        BeginMode2D(quarter);
        if (Lit) Lights(feet, biome);
        EndMode2D();
        lens.EndLights();
        if (Detail == 2) lens.Bloom();
        lens.Present(time, (bottom - 24 - lavaY) / (bottom - top - 48));
    }

    void Animate(float dt)
    {
        time += dt;
        landedAge += dt;
        trauma = Max(0, trauma - dt * 1.9f);
        if (Game.Surging && Game.InRun) trauma = Max(trauma, .24f);
        punch *= Exp(-9 * dt);
        hurt = Max(0, hurt - dt * 2.6f);
        wallBump = Max(0, wallBump - dt);
        frost += ((Game.Frozen ? 1 : 0) - frost) * (1 - Exp(-7 * dt));
        sparks.Update(dt);
        bunny.Update(dt, time);
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            var n = notes[i];
            n.Age += dt;
            if (n.Age > .95f) notes.RemoveAt(i); else notes[i] = n;
        }
        var s = Game.S;
        if (s.Phase == Phase.Rocket)
            for (int i = 0; i < 2; i++)
                sparks.Add(kit.Halo, s.Feet + new Vector2(Sin(time * 90 + i) * 6, 14), new(Sin(time * 50 + i * 2) * 50, 240), .32f, .8f, i == 0 ? Fire : Kit.Gold, true, grow: -1.5f);
        if (s.Flow >= 10 && s.Phase is Phase.Jump && (drip -= dt) < 0)
        {
            drip = .018f;
            sparks.Add(kit.Halo, s.Feet - new Vector2(Sin(time * 70) * 6, 8), new(0, 30), .35f, .35f + Game.Multiplier * .07f, Flame(Game.Multiplier), true, grow: -.8f);
        }
        if (s.Phase == Phase.Splash && s.Age is > .1f and < .9f && (drip -= dt) < 0)
        {
            drip = .03f;
            sparks.Burst("glow", new(s.Feet.X + Sin(time * 91) * 30, s.Lava), 2, 240, .6f, .5f, Fire, true, 500, 1);
        }
    }

    static Color Flame(int multiplier) => multiplier switch { 2 => new(255, 150, 50, 255), 3 => new(255, 90, 170, 255), 4 => new(110, 220, 255, 255), _ => Fire };

    void World(Vector2 feet)
    {
        var s = Game.S;
        Backdrop();
        foreach (var f in s.Floors)
        {
            float y = Climb.RowY(f.Row);
            if (y < top - 50 || y > bottom + 150) continue;
            if (f.Row == 0) { kit.Put(art.Floor, new(160, y), new(.5f, 6f / 140), new(1)); Lesson(y + 74); continue; }
            Ledge(f, Lane.Left, y);
            Ledge(f, Lane.Right, y);
        }
        if (Best > 5 && Climb.RowY(Best) is var mark && mark > top - 30 && mark < bottom) Record(mark);
        Embers();
        foreach (var f in s.Floors)
        {
            float y = Climb.RowY(f.Row);
            if (y < top - 100 || y > bottom + 150) continue;
            for (var side = Lane.Left; side <= Lane.Right; side++)
                if (f.Item(side) != Item.None) Pickup(f.Item(side), Game.ItemAt(f, side));
            Foe(f, y);
        }
        sparks.Draw(false);
        Gulp();
        if (!Bare && s.Phase is not (Phase.Splash or Phase.Over))
        {
            bunny.Draw(Game, feet, Skin, time);
            if (s.Shield)
            {
                float wobble = 1 + .035f * Sin(time * 6);
                kit.Put(art.Bubble, feet - new Vector2(0, 14), new(.5f), new(.92f * wobble, .92f / wobble));
            }
        }
        BeginBlendMode(BlendMode.Additive);
        sparks.Draw(true);
        EndBlendMode();
        bool drowned = s.Phase is Phase.Splash or Phase.Over;
        if (!drowned) lens.Lava(kit.Blank, 24, 296, lavaY, bottom, time, lavaY);
        Walls();
        if (drowned) lens.Lava(kit.Blank, left, right, lavaY, bottom, time, lavaY);
        Motes();
        foreach (var n in notes)
        {
            float rise = 26 * (1 - Exp(-n.Age * 5)), pop = Min(1, n.Age * 9) * (1 + .35f * Exp(-n.Age * 12));
            float x = Math.Clamp(n.At.X, 72, 248), y = n.At.Y - rise;
            var color = Fade(n.Color, Min(1, (.95f - n.Age) * 4));
            if (n.Value > 0) kit.Number(n.Value, x, y, n.Size * pop, color, outline: 1.6f, before: '+');
            else kit.Text(n.Text, x, y, n.Size * pop, color, outline: 1.6f);
        }
    }

    /// <summary>Glows behind pickups and under hot ledges, together so the blend mode only changes once.</summary>
    void Embers()
    {
        BeginBlendMode(BlendMode.Additive);
        foreach (var (at, strength) in embers) kit.Draw(kit.Halo, at, new(.5f), new(3.4f, 1.4f), 0, Fade(Fire, strength));
        embers.Clear();
        foreach (var f in Game.S.Floors)
        {
            float y = Climb.RowY(f.Row);
            if (y < top - 100 || y > bottom + 150) continue;
            for (var side = Lane.Left; side <= Lane.Right; side++)
                if (f.Item(side) > Item.Gold) kit.Glow(Game.ItemAt(f, side), 34, Kit.Sky, .45f + .2f * Sin(time * 5));
        }
        EndBlendMode();
    }

    void Backdrop()
    {
        // Far layers trail behind the camera, and swap between areas as the rabbit climbs.
        int zone = Game.Map.ZoneAt((int)((Climb.Ground - camera - 300) / Climb.Step)), biome = Game.Map.Zones[zone].Area;
        float into = 1;
        if (zone > 0) into = Math.Clamp(((Climb.Ground - camera - 300) / Climb.Step - Game.Map.Zones[zone].Start) / 4, 0, 1);
        void Layer(int i, float alpha)
        {
            // Kept dim and cool so ledges and monsters always read first.
            Kit.Tile(backs[i], -10, 330, top, bottom, 340, -camera * .72f, tint: Fade(new Color(158, 158, 172, 255), alpha));
            Kit.Tile(mids[i], -10, 330, top, bottom, 340, -camera * .42f, tint: Fade(new Color(140, 140, 156, 255), alpha));
        }
        if (into < 1) Layer(Game.Map.Zones[zone - 1].Area, 1);
        Layer(biome, into);
        // Slanted light from high above
        if (biome is 0 or 2 or 5 && Lit)
        {
            BeginBlendMode(BlendMode.Additive);
            for (int i = 0; i < 3; i++)
                kit.Draw(kit.Halo, new(110 + i * 55, camera + 150), new(.5f), new(2.6f + i, 30), 14 + i * 3 + Sin(time * .3f + i) * 2,
                    Fade(Looks[biome].Glow, .085f + .03f * Sin(time * .7f + i * 2)));
            EndBlendMode();
        }
    }

    void Walls()
    {
        const float width = 512 / 3f, tile = 2048 / 3f, lip = 60;
        var zones = Game.Map.Zones;
        for (int z = 0; z < zones.Length; z++)
        {
            int i = zones[z].Area;
            float start = z == 0 ? bottom : Climb.RowY(zones[z].Start) + 90;
            float end = z == zones.Length - 1 ? top : Climb.RowY(zones[z + 1].Start) - 60;
            if (start < top || end > bottom) continue;
            void Side(float from, float to, float fade0, float fade1)
            {
                float t = Max(from, top), b = Min(to, bottom);
                if (b <= t) return;
                float A(float y) => from == to ? 1 : fade0 + (fade1 - fade0) * (y - from) / (to - from);
                Kit.Tile(walls[i], lip - width, lip, t, b, tile, 0, false, A(t), A(b));
                Kit.Tile(walls[i], 320 - lip, 320 - lip + width, t, b, tile, 297, true, A(t), A(b));
                var deep = Looks[i].Deep;
                Shade(left, lip - width + 1);
                Shade(320 - lip + width - 1, right);
                void Shade(float x0, float x1)
                {
                    if (x1 > x0) DrawRectangleGradientV((int)Floor(x0), (int)Floor(t), (int)Ceiling(x1 - x0) + 1, (int)Ceiling(b - t) + 1, Fade(deep, A(t)), Fade(deep, A(b)));
                }
            }
            Side(Max(end, top), z == 0 ? start : start - 150, 1, 1);
            if (z > 0) Side(start - 150, start, 1, 0);
        }
        if (Bare) return;
        // Painted floor numbers
        int low = (int)((Climb.Ground - bottom) / Climb.Step), high = (int)((Climb.Ground - top) / Climb.Step) + 1;
        for (int row = Math.Max(10, low - low % 10); row <= high; row += 10)
            for (float x = 18; x < 320; x += 284)
                kit.Number(row, x, Climb.RowY(row) - 8, 17, Fade(Kit.Cream, .8f), outline: 1.5f);
    }

    void Lesson(float y)
    {
        if (Game.S.Highest > 0) return;
        void Key(float x, float cy, string text, bool down)
        {
            DrawRectangleRounded(new(x - 11, cy - 9, 22, 22), .3f, 6, new(120, 40, 40, 255));
            DrawRectangleRounded(new(x - 11, cy - (down ? 9 : 11), 22, 21), .3f, 6, down ? Kit.Gold : new(255, 138, 69, 255));
            kit.Text(text, x, cy - (down ? -.5f : 1), 14, Kit.Ink);
        }
        bool beat = time % 1.1f < .3f;
        Key(98, y, "A", beat);
        Key(222, y, "D", time % 1.1f is > .55f and < .85f);
        kit.Text("JUMP LEFT", 98, y + 22, 11, Kit.Cream, small: true);
        kit.Text("JUMP RIGHT", 222, y + 22, 11, Kit.Cream, small: true);
        kit.Text("or arrows, or tap a side", 160, y + 40, 11, Fade(Kit.Cream, .7f), small: true);
    }

    void Record(float y)
    {
        for (int x = 48; x < 272; x += 12) kit.Line(new(x, y + 5), new(x + 6, y + 5), 1.6f, Fade(Kit.Gold, .55f));
        kit.Text($"YOUR BEST  {Best}", 160, y - 4, 12, Fade(Kit.Gold, .9f), outline: 1.2f);
    }

    void Ledge(Floor f, Lane side, float y)
    {
        var kind = f.Kind(side);
        float grow = 1;
        if (kind == Kind.None)
        {
            // A broken ledge pushes back out of the wall just before it can be used again.
            if (f.Back(side) == 0 || (f.Back(side) - Game.S.Ticks) * Climb.Tick is not (< .3f and var wait)) return;
            kind = f.Was(side);
            grow = 1 - wait / .3f;
        }
        float dir = side == Lane.Left ? 1 : -1, edge = side == Lane.Left ? Climb.LeftEdge : Climb.RightEdge + Climb.LedgeWidth;
        float wear = grow < 1 ? 0 : 1 - Game.Remaining(f, side), danger = Math.Clamp((wear - .5f) * 2, 0, 1);
        if (landedRow == f.Row && landedAge < .4f && kind != Kind.Spring) y += 4.5f * Exp(-landedAge * 11) * Cos(landedAge * 26);
        edge += danger * 1.7f * Sin(time * 83);
        y += danger * danger * 1.4f * Sin(time * 67);
        var anchor = new Vector2(4f / 95, 9f / 38);
        var scale = new Vector2(dir * grow, 1);
        ref readonly var stone = ref kind == Kind.Brittle ? ref art.Brittle : ref art.Ledges[Game.Map.AreaAt(f.Row) * 2 + f.Row % 2];
        float middle = edge + dir * Climb.LedgeWidth / 2;
        switch (kind)
        {
            case Kind.Spring:
                float squash = landedRow == f.Row && landedAge < .6f ? Exp(-landedAge * 7) * Cos(landedAge * 30) * .42f : 0;
                kit.Put(art.Spring, new(middle, y + 38), new(.5f, 1), new Vector2(1 + squash * .4f, 1 - squash) * grow);
                return;
            case Kind.Glider:
                float x = Game.GliderX(f);
                for (int i = 0; i < 9; i++) kit.Draw(kit.Dot, new(80 + i * 20, y + 10), new(.5f), new(.09f), 0, Fade(Kit.Cream, .5f));
                kit.Put(art.Glider, new Vector2(x, y) + new Vector2(danger * Sin(time * 83), 0), new(.5f, 7f / 40), new(grow));
                (middle, edge) = (x, x - dir * Climb.LedgeWidth / 2);
                break;
            case Kind.Phase:
                float solid = Game.Presence(f);
                kit.Put(art.Phase, new(edge, y), anchor, scale, 0, .16f + .84f * solid);
                break;
            case Kind.Spikes:
                float up = Game.SpikeHeight(f), jitter = up is > 0 and < .5f ? Sin(time * 90) * .8f : 0;
                for (int i = 0; i < 5; i++) kit.Put(art.Spike, new(edge + dir * (11 + i * 16.2f) + jitter, y + 3 + (1 - up) * 23), new(.5f, 1), new(1));
                kit.Put(stone, new(edge, y), anchor, scale);
                kit.Put(art.Spikebase, new(edge, y), new(4f / 95, 3f / 14), scale);
                break;
            default:
                kit.Put(stone, new(edge, y), anchor, scale);
                if (kind == Kind.Thorn) kit.Put(art.Thorns, new(edge, y - 3), new(4f / 95, 20f / 34), new(dir * grow, 1));
                break;
        }
        if (wear > 0) Cracks(f.Row, middle, y, dir, wear, danger);
    }

    /// <summary>Fractures spread from the landing point, heat up, and drop flakes as time runs out.</summary>
    void Cracks(int row, float middle, float y, float dir, float wear, float danger)
    {
        float pulse = .75f + .25f * Sin(time * 26), heat = Math.Clamp((wear - .3f) * 2.2f, 0, 1);
        var core = Fade(new Color(255, (int)(200 - 90 * danger), 70, 255), heat);
        void Crack(Vector2 a, Vector2 b, float amount)
        {
            if (amount <= 0) return;
            var tip = Vector2.Lerp(a, b, Min(1, amount));
            kit.Line(a, tip, 2.7f, Kit.Ink);
            if (heat > 0) kit.Line(a, tip, 1.5f, core);
        }
        for (int i = 0; i < 5; i++)
        {
            float depth = Math.Clamp((wear - i * .12f) * 2.6f, 0, 1);
            if (depth <= 0) break;
            float turn = (i % 2 == 0 ? 1 : -1) * dir, bias = (row * 13 + i * 7) % 9 - 4;
            var root = new Vector2(middle + turn * (4 + 8.5f * i + bias * .6f), y - 1);
            var bend = root + new Vector2(-turn * (4 + bias * .6f), 6 + bias * .4f);
            var fork = bend + new Vector2(turn * (4 + i), 5 - bias * .25f);
            Crack(root, bend, depth * 3);
            Crack(bend, fork, depth * 3 - 1);
            Crack(bend, bend + new Vector2(-turn * (7 + bias * .5f), 4 + bias * .5f), depth * 3 - 1.3f);
            Crack(fork, fork + new Vector2(-turn * 4, 6), depth * 3 - 2);
        }
        if (heat <= 0) return;
        embers.Add((new(middle, y + 8), heat * pulse * .5f));
    }

    void Pickup(Item item, Vector2 at)
    {
        float sway = Sin(time * 2.6f + at.Y) * 9;
        if (item == Item.Carrot) kit.Draw(art.Carrot, at, .8f, 16 + sway);
        else if (item == Item.Gold) kit.Draw(art.Gold, at, 1 + .05f * Sin(time * 7), 16 + sway);
        else
        {
            float beat = 1 + .06f * Sin(time * 5);
            kit.Draw(art.Orbs[(int)item], at - new Vector2(0, 4), beat * .86f);
        }
    }

    void Foe(Floor f, float y)
    {
        switch (f.Foe)
        {
            case global::Foe.Bat:
                var p = Game.BatAt(f, time0(Game));
                float flap = Sin(time * 21 + f.Row), lean = Cos(Game.Time * 2 + f.Offset) * 9;
                for (int side = -1; side <= 1; side += 2)
                    kit.Put(art.Wing, p + new Vector2(side * 6, -1 - flap * 1.5f), new(.05f, .38f), new(side * (.82f + .2f * flap), .85f), side * flap * 34 + lean);
                kit.Draw(art.Bat, p - new Vector2(0, flap * 2.5f), .82f, lean);
                break;
            case global::Foe.Ghost:
                var (at, solid) = Game.GhostAt(f);
                float side2 = at.X < 160 ? 1 : -1;
                kit.Put(art.Ghost, at, new(.5f), new Vector2(side2 * (1 + .05f * Sin(time * 5)), 1 - .05f * Sin(time * 5)) * (.6f + .24f * solid), Sin(time * 3 + f.Row) * 6, .1f + .85f * solid);
                break;
            case global::Foe.Spider:
                var spider = Game.SpiderAt(f);
                kit.Line(new(160, y - 190), spider - new Vector2(0, 8), 1.4f, Fade(Color.White, .55f));
                kit.Draw(art.Spider, spider, .78f, Sin(time * 3 + f.Row) * 5);
                break;
            case global::Foe.Toad:
                var (reach, puff) = Game.Toad(f);
                float face = f.FoeSide == Lane.Left ? 1 : -1, tx = Climb.LaneX(f.FoeSide);
                if (reach > 0)
                {
                    float tip = tx + face * (14 + 164 * reach);
                    Span<Vector2> tongue = stackalloc Vector2[9];
                    for (int i = 0; i < 9; i++) tongue[i] = new(tx + face * 12 + (tip - tx - face * 12) * i / 8, y - 17 + Sin(i * 1.4f + time * 40) * 1.4f);
                    kit.Ribbon(art.Tongue, tongue, 11);
                    kit.Tint(kit.Dot, new(tip, y - 17), .56f, Kit.Ink);
                    kit.Tint(kit.Dot, new(tip, y - 17), .44f, new(255, 95, 134, 255));
                }
                float breathe = 1 + .03f * Sin(time * 3 + f.Row) + puff * .16f;
                kit.Put(reach > 0 || puff > .8f ? art.Toadopen : art.Toad, new(tx + Sin(time * 70) * puff * 1.6f, y + 1), new(.46f, .93f),
                    new(face * .86f * breathe, .86f * (breathe - puff * .06f)));
                break;
            case global::Foe.Icicle:
                var ice = Game.IcicleAt(f);
                bool loose = f.Trigger > 0 && ice.Y > y - 69;
                float tremble = f.Trigger > 0 && !loose ? Sin(time * 95) * 1.7f : 0;
                if (!loose || ice.Y < y + 60) for (int i = -1; i <= 1; i++) kit.Tint(kit.Dot, new(ice.X + i * 9, y - 71), .5f - Abs(i) * .1f, new(225, 243, 255, 255));
                kit.Put(art.Icicle, ice + new Vector2(tremble, -3), new(.5f, 0), new(.82f));
                break;
            case global::Foe.Wheel:
                var hub = new Vector2(160, y - 36);
                kit.Line(hub, Game.WheelAt(f, 3), 4.5f, Kit.Ink);
                kit.Line(hub, Game.WheelAt(f, 3), 1.8f, new(150, 140, 170, 255));
                kit.Draw(art.Hub, hub, .8f, time * 90);
                for (int i = 1; i <= 3; i++) kit.Draw(art.Fireball, Game.WheelAt(f, i), .55f + .04f * i + .04f * Sin(time * 20 + i), time * 200);
                break;
        }
        static float time0(Climb g) => g.Time;
    }

    void Gulp()
    {
        var s = Game.S;
        if (s.Bite == Bite.Away) return;
        float face = s.BiteSide == Lane.Left ? 1 : -1, reach = Game.BiteReach(), y = Climb.RowY(s.BiteRow) - 24;
        if (s.Bite == Bite.Warn)
        {
            // The whole row he is about to cross flushes red.
            float flash = .5f + .5f * Sin(time * 24);
            DrawRectangleGradientH(face > 0 ? 42 : 160, (int)y - 24, 118, 46, Fade(Kit.Red, face > 0 ? .5f * flash : 0), Fade(Kit.Red, face > 0 ? 0 : .5f * flash));
            kit.Text("!", 160, y, 34, Fade(Kit.Red, .5f + .5f * flash), outline: 2);
        }
        float peek = s.Bite == Bite.Warn ? 18 + 4 * Sin(time * 46) : 0;
        float nose = Game.BitePoint(reach).X + face * peek;
        var hinge = new Vector2(nose - face * 72, y + 6);
        Span<Vector2> body = stackalloc Vector2[14];
        float root = face > 0 ? Min(left, -60) : Max(right, 380);
        for (int i = 0; i < 14; i++)
        {
            float t = i / 13f;
            body[i] = new(root + (hinge.X + face * 10 - root) * t, hinge.Y - 9 + Sin(t * 9 - time * 13) * 7 * (1 - t));
        }
        // Flip the strip so his belly always faces down.
        kit.Ribbon(art.Scales, body, face > 0 ? 46 : -46, repeat: true);
        float open = s.Bite == Bite.Warn ? 14 + 3 * Sin(time * 40) : s.Bite == Bite.Strike ? 26 * Max(0, 1 - reach * reach) + 3 : 5;
        kit.Put(art.Gulpjaw, hinge + new Vector2(0, 2), new(10f / 96, 14f / 42), new(face, 1), face * open);
        kit.Put(art.Gulptop, hinge, new(10f / 104, 54f / 76), new(face, 1), -face * open * .7f);
    }

    void Motes()
    {
        int biome = Game.Map.AreaAt(Game.S.Highest);
        float h = bottom - top;
        BeginBlendMode(BlendMode.Additive);
        for (int i = 0; i < 44; i++)
        {
            float a = i * .61803f % 1, b = i * .7548f % 1, c = i * .5698f % 1;
            float drift = biome switch { 3 => 34 + 40 * c, 4 => -40 - 55 * c, 2 => -10 - 12 * c, _ => -6 * c };
            float wrap = (b * h + time * drift - camera * (.25f + .5f * c)) % h;
            var at = new Vector2(50 + a * 220 + Sin(time * (.4f + c) + i) * 12, top + (wrap < 0 ? wrap + h : wrap));
            float twinkle = .5f + .5f * Sin(time * (1.4f + 2 * c) + i * 1.7f);
            var look = Looks[biome];
            if (biome == 3) kit.Tint(kit.Dot, at, .05f + .07f * c, Fade(Color.White, .55f));
            else if (biome == 4) kit.Tint(kit.Halo, at, .16f + .14f * c, Fade(Fire, .5f + .5f * twinkle));
            else if (biome is 1 or 5) kit.Tint(kit.Star, at, .16f + .22f * c, Fade(look.Accent, twinkle * twinkle * .8f));
            else kit.Tint(kit.Halo, at, .18f + .2f * c, Fade(look.Accent, twinkle * twinkle * .8f));
        }
        EndBlendMode();
    }

    void Lights(Vector2 feet, int biome)
    {
        var s = Game.S;
        var look = Looks[biome];
        kit.Glow(new(160, camera + 200), 330, look.Glow, .14f);
        if (s.Phase is not (Phase.Splash or Phase.Over))
        {
            var warm = s.Phase == Phase.Rocket ? Fire : s.Flow >= 10 ? Flame(Game.Multiplier) : new Color(255, 214, 170, 255);
            kit.Glow(feet - new Vector2(0, 12), s.Phase == Phase.Rocket ? 190 : 125, warm, .62f);
        }
        if (lavaY < bottom + 160)
        {
            var hot = Kit.Mix(Fire, Kit.Sky, frost);
            float flicker = .8f + .06f * Sin(time * 9) + .05f * Sin(time * 23);
            for (int i = 0; i < 4; i++) kit.Glow(new(40 + i * 80, lavaY + 10), 170, hot, flicker * .75f);
            // The lava lights itself, and less and less of the rock beside it. A splash fills the whole view.
            bool flood = s.Phase is Phase.Splash or Phase.Over;
            int from = flood ? (int)left : 24, to = flood ? (int)right : 296, level = (int)lavaY, deep = (int)Max(0, bottom - lavaY);
            Color lit = new(150, 150, 150, 255), dark = new(150, 150, 150, 0);
            DrawRectangle(from, level, to - from, deep, lit);
            if (!flood)
            {
                DrawRectangleGradientH(from - 130, level, 130, deep, dark, lit);
                DrawRectangleGradientH(to, level, 130, deep, lit, dark);
            }
        }
        foreach (var f in s.Floors)
        {
            float y = Climb.RowY(f.Row);
            if (y < top - 60 || y > bottom + 60) continue;
            for (var side = Lane.Left; side <= Lane.Right; side++)
            {
                var item = f.Item(side);
                if (item != Item.None) kit.Glow(Game.ItemAt(f, side), item == Item.Carrot ? 34 : 62, item is Item.Carrot or Item.Gold ? Kit.Gold : Kit.Sky, item == Item.Carrot ? .4f : .7f);
                if (f.Kind(side) == Kind.Phase) kit.Glow(new(Climb.LaneX(side), y + 6), 64, Looks[1].Accent, .5f * Game.Presence(f));
            }
            if (f.Foe == global::Foe.Wheel) for (int i = 1; i <= 3; i++) kit.Glow(Game.WheelAt(f, i), 52, Fire, .75f);
            if (f.Foe == global::Foe.Ghost) { var (at, solid) = Game.GhostAt(f); kit.Glow(at, 62, new(200, 160, 255, 255), .7f * solid); }
            if (f.Foe == global::Foe.Bat) kit.Glow(Game.BatAt(f, Game.Time), 40, Kit.Red, .4f);
        }
        if (s.Bite != Bite.Away) kit.Glow(Game.BitePoint(Game.BiteReach()), 120, s.Bite == Bite.Warn ? Kit.Red : Kit.Gold, .7f);
        if (biome == 4) for (int i = 0; i < 5; i++)
            {
                float y = top + ((i * 150 - top) % (bottom - top) + (bottom - top)) % (bottom - top);
                for (float x = 26; x < 320; x += 268) kit.Glow(new(x, y), 80, Fire, .4f + .15f * Sin(time * 3 + i));
            }
        sparks.Draw(true);
    }

    public void Dispose()
    {
        lens.Dispose();
        foreach (var t in walls.Concat(backs).Concat(mids)) UnloadTexture(t);
    }
}

/// <summary>The world's sprites, looked up by name once at the start.</summary>
sealed class Art(Kit kit)
{
    public readonly Kit.Sprite Bat = kit["bat"], Brittle = kit["brittle"], Bubble = kit["bubble"], Carrot = kit["carrot"],
        Fireball = kit["fireball"], Floor = kit["floor"], Ghost = kit["ghost"], Glider = kit["glider"],
        Gold = kit["gold"], Gulpjaw = kit["gulpjaw"], Gulptop = kit["gulptop"], Hub = kit["hub"],
        Icicle = kit["icicle"], Phase = kit["phase"], Scales = kit["scales"], Spider = kit["spider"],
        Spike = kit["spike"], Spikebase = kit["spikebase"], Spring = kit["spring"], Thorns = kit["thorns"],
        Toad = kit["toad"], Toadopen = kit["toadopen"], Tongue = kit["tongue"], Wing = kit["wing"];
    /// <summary>Two shapes for each area.</summary>
    public readonly Kit.Sprite[] Ledges = [.. Enumerable.Range(0, 12).Select(i => kit[$"ledge{i / 2}{(i % 2 == 0 ? "a" : "b")}"])];
    public readonly Kit.Sprite[] Orbs = [.. Enumerable.Range(0, (int)Item.Random).Select(i => i > (int)Item.Gold ? kit[$"orb{i}"] : default)];
}
