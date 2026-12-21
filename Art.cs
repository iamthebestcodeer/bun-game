using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static System.MathF;

sealed class Art : IDisposable
{
    readonly Climb g;
    readonly Dictionary<string, Texture2D> images = [];
    readonly Font font;
    static readonly string[] KeyNames = ["W", "A", "S", "D"];
    static readonly Color Ink = new(25, 11, 25, 255), Bun = new(239, 117, 73, 255), Gold = new(255, 226, 114, 255);
    public Rectangle Button => g.State == Phase.Title ? new(91, 400, 138, 56) : new(73, 454, 174, 63);

    public static readonly Rectangle SongButton = new(76, 528, 168, 28);
    public void DrawSong(string name, bool muted, bool menu)
    {
        var box = SongButton;
        if (!menu) box.Y = 12;
        DrawRectangleRounded(box, 1, 10, Fade(Ink, .92f));
        DrawRectangleRounded(new(box.X + 8, box.Y + 5, 18, 18), .4f, 4, Gold);
        Text("B", box.X + 17, box.Y + 14, 12, Ink);
        Text(name, 160, box.Y + 14, 14, Color.White);
        Text(muted ? "off" : ">", 226, box.Y + 14, 13, Gold);
    }

    public Art(Climb game)
    {
        g = game;
        foreach (string name in new[] { "poster", "result", "cave", "haunt", "moss", "stone", "floor", "icon", "ghost", "wing", "shade" })
        {
            var tex = LoadTexture($"assets/{name}.png");
            SetTextureFilter(tex, TextureFilter.Bilinear);
            images.Add(name, tex);
        }
        font = LoadFontEx("assets/Outfit.ttf", 96, Enumerable.Range(32, 95).ToArray(), 95);
        SetTextureFilter(font.Texture, TextureFilter.Bilinear);
    }
    public void Dispose()
    {
        foreach (var tex in images.Values) UnloadTexture(tex);
        UnloadFont(font);
    }

    void Sprite(string name, float x, float y, float w, float h, float alpha = 1, float angle = 0, Vector2 origin = default)
    {
        var tex = images[name];
        DrawTexturePro(tex, new(0, 0, CopySign(tex.Width, w), CopySign(tex.Height, h)),
            new(x, y, Abs(w), Abs(h)), origin, angle, Fade(Color.White, alpha));
    }

    void Text(string text, float x, float y, float size, Color color)
    {
        var dim = MeasureTextEx(font, text, size, 0);
        DrawTextEx(font, text, new Vector2(x, y) - dim / 2, size, 0, color);
    }

    public void Draw(Vector2 mouse, bool paused, bool muted, int best)
    {
        if (g.State is Phase.Title or Phase.Result)
        {
            bool title = g.State == Phase.Title;
            var name = title ? "poster" : "result";
            Sprite(name, 0, 0, 320, 568);
            if (CheckCollisionPointRec(mouse, Button))
            {
                var b = Button;
                DrawTexturePro(images[name], new(b.X * 2, b.Y * 2, b.Width * 2, b.Height * 2),
                    new(b.X - 2, b.Y - 1, b.Width + 4, b.Height + 2), Vector2.Zero, 0, Color.White);
            }
            if (!title)
            {
                Text(Round(g.Score * Min(1, g.Age * 3)).ToString(), 160, 285, 48, Gold);
                Text($"BEST   {best}", 160, 340, 14, Gold);
            }
            return;
        }
        float violet = Clamp01((g.Highest - 30) / 6f);
        if (violet < 1) Wall("cave", 1);
        if (violet > 0) Wall("haunt", violet);
        if (violet > 0)
            for (int i = 0; i < 36; i++)
                DrawCircleV(new(91 + i * 49.62f % 138, (i * 79.45f - g.Camera * .59f) % 568), .4f + i % 3 * .28f,
                    Fade(new(186, 220, 255, 255), violet * (.55f + .4f * Sin(g.Time * 3 + i))));
        foreach (var (i, mask) in g.Floors)
        {
            float y = Round(Climb.Ground - i * Climb.Step - g.Camera);
            if (y is < -30 or > 590) continue;
            if (i == 0)
            {
                Sprite("floor", 42, y, 236, 130);
                DrawRectangleRec(new(42, y + 119, 236, 12), new(57, 32, 58, 255));
                if (g.Highest == 0) Controls(y + 90);
                continue;
            }
            string tile = i >= 34 ? "stone" : "moss";
            if ((mask & Lane.Left) != 0) Ledge(tile, i, Lane.Left, y);
            if ((mask & Lane.Right) != 0) Ledge(tile, i, Lane.Right, y);
        }
        foreach (var piece in g.Breaks)
            Crumble(piece.Row, piece.Side, g.Time - piece.Time);
        foreach (int i in g.Enemies.Keys)
        {
            var p = g.Enemy(i) - new Vector2(0, g.Camera);
            if (p.Y is < -24 or > 592) continue;
            if (i >= 35) Sprite("ghost", p.X, p.Y, 30, 40, 1, 7 * Sin(g.Time * 4 + i), new(15, 18));
            else Bat(p);
        }
        if (g.State != Phase.Splash) Rabbit();
        Lava();
        foreach (var spark in g.Sparks)
        {
            var p = spark.Position - new Vector2(0, g.Camera);
            DrawLineEx(p, p + spark.Speed * .03f, Min(4, spark.Life * 23), spark.Magic ? new(236, 203, 255, 255) : Bun);
        }
        Sprite("shade", 0, 0, 320, 568);
        if (g.Highest == 0 || muted || mouse is { X: > 262, Y: < 55 }) Speaker(muted);
        if (paused)
        {
            DrawRectangle(0, 0, 320, 568, Fade(Ink, .78f));
            Text("Paused", 160, 260, 33, Gold);
            Text("Space or tap to resume  -  R to restart", 160, 300, 14, Color.White);
        }
    }

    static float Edge(Lane side) => side == Lane.Left ? Climb.LeftEdge : Climb.RightEdge;

    void Ledge(string tile, int row, Lane side, float y)
    {
        float x = Edge(side);
        float wear = 1 - g.Remaining(row, side);
        float danger = Clamp01((wear - .53f) * 2.2f);
        x += danger * 1.9f * Sin(g.Time * 81);
        float width = side == Lane.Left ? Climb.LedgeWidth : -Climb.LedgeWidth;
        Sprite(tile, x, y - 3, width, 23, 1 - .38f * danger);
        if (wear <= 0) return;

        // Fractures branch out from the landing point, then glow through the stone.
        float pulse = .72f + .28f * Sin(g.Time * 28);
        float heat = Clamp01((wear - .28f) * 2.4f);
        var glow = Fade(new Color(255, 76, 21, 255), heat * pulse * .44f);
        var core = Fade(new Color(255, 175 + (int)(60 * pulse - 106 * danger), 65, 255), heat);
        float facing = side == Lane.Left ? 1 : -1;
        float middle = x + Climb.LedgeWidth / 2f;
        for (int i = 0; i < 4; i++)
        {
            float depth = Clamp01((wear - i * .16f) * 3.5f);
            if (depth <= 0) break;
            float dir = (i % 2 == 0 ? 1 : -1) * facing;
            float bias = ((row * 13 + i * 7) % 9) - 4;
            float cx = middle + dir * (7 + 9 * i + bias * .6f);
            var root = new Vector2(cx, y - 1);
            var bend = root + new Vector2(-dir * (5 + bias * .6f), 6 + bias * .5f);
            var fork = bend + new Vector2(dir * (3 + i), 4 - bias * .25f);
            var end = fork + new Vector2(-dir * (4 - bias * .6f), 8);
            Crack(root, bend, Clamp01(depth * 3), glow, core);
            if (depth > .33f)
            {
                Crack(bend, fork, Clamp01(depth * 3 - 1), glow, core);
                Crack(bend, bend + new Vector2(-dir * (7 + bias * .6f), 4 + bias * .7f), depth * depth, glow, core);
            }
            if (depth > .66f) Crack(fork, end, Clamp01(depth * 3 - 2), glow, core);
            // Small flakes loosen before the support gives way.
            float t = (wear - i * .16f) * 2.6f;
            if (t > 1) continue;
            DrawRectanglePro(new(end.X + dir * t * 7, y + 16 + 36 * t * t, 5, 4),
                new(2, 2), dir * t * 210, Fade(row < 34 ? new Color(126, 152, 190, 255) : new Color(187, 128, 219, 255), 1 - t));
        }
    }

    static void Crack(Vector2 start, Vector2 end, float amount, Color glow, Color core)
    {
        var tip = Vector2.Lerp(start, end, amount);
        DrawLineEx(start, tip, 3, Ink);
        DrawLineEx(start, tip, 5, glow);
        DrawLineEx(start, tip, 1.5f, core);
    }

    void Crumble(int row, Lane side, float age)
    {
        var tex = images[row < 34 ? "moss" : "stone"];
        float x = Edge(side), y = Climb.Ground - row * Climb.Step - g.Camera;
        if (y > 568) return;
        const int count = 6;
        float width = Climb.LedgeWidth / (float)count;
        float sourceWidth = tex.Width / (float)count;
        for (int i = 0; i < count; i++)
        {
            float sign = side == Lane.Left ? 1 : -1;
            float dx = (i - 2.5f) * sign;
            float t = age * (1 + .12f * (i % 3));
            var center = new Vector2(x + Climb.LedgeWidth / 2f + dx * (width + 24 * t),
                y + 8 + t * (530 * t - 28 + i * 9));
            DrawTexturePro(tex, new(i * sourceWidth, 0, sourceWidth * sign, tex.Height),
                new(center.X, center.Y, width, 23), new(width / 2, 11), dx * t * 132,
                Fade(Color.White, .8f * Clamp01(1 - age / .42f)));
        }
    }

    void Wall(string name, float opacity)
    {
        float offset = -g.Camera % 740;
        for (int i = -2; i < 2; i++)
        {
            float y = Round(offset + i * 370);
            if (y >= -370 && y <= 568) Sprite(name, 0, y, 320, i % 2 == 0 ? 370 : -370, opacity);
        }
    }

    void Controls(float y)
    {
        for (int i = 0; i < 8; i++)
        {
            int k = i % 4;
            float x = (i < 4 ? 92 : 188) + (k == 0 ? 20 : (k - 1) * 20);
            float cy = y - (k == 0 ? 18 : 0);
            DrawRectangleRec(new(x - 9, cy - 7, 18, 17), new(149, 43, 34, 255));
            DrawRectangleRec(new(x - 9, cy - 8, 18, 15), k == 1 + 2 * ((int)(g.Time * 2) % 2) ? Color.White : Bun);
            if (i < 4) Text(KeyNames[i], x, cy - 1, 10, Ink);
            else
            {
                Vector2 d = k switch { 0 => -Vector2.UnitY, 1 => -Vector2.UnitX, 2 => Vector2.UnitY, _ => Vector2.UnitX };
                var p = new Vector2(x, cy - 1);
                DrawLineEx(p - d * 4, p + d * 4, 1.3f, Ink);
                for (int s = -1; s <= 1; s += 2) DrawLineEx(p + d * 4, p + new Vector2(d.Y, -d.X) * s * 3, 1.3f, Ink);
            }
        }
        Text("or", 160, y, 9, Bun);
    }

    static void Speaker(bool muted)
    {
        DrawRectangle(273, 29, 8, 8, Color.White);
        DrawTriangle(new(276, 33), new(286, 42), new(286, 23), Color.White);
        if (muted)
        {
            DrawLineEx(new(291, 28), new(300, 37), 2, Color.White);
            DrawLineEx(new(291, 37), new(300, 28), 2, Color.White);
        }
        else for (int r = 8; r <= 14; r += 6) DrawRing(new(285, 33), r - 1, r + 1, -45, 45, 16, Color.White);
    }

    void Bat(Vector2 p)
    {
        float flap = Sin(g.Time * 19 + p.Y * .01f);
        DrawCircleV(p, 6, new(90, 0, 33, 255));
        for (int s = -1; s <= 1; s += 2)
        {
            Sprite("wing", p.X, p.Y, s * 19, 23, 1, s * flap * 47, new(s < 0 ? 19 : 0, 11));
            DrawLineEx(p + new Vector2(s * 3, -3), p + new Vector2(s * 6, -10), 3, new(221, 22, 67, 255));
            DrawCircleV(p + new Vector2(s * 2, -1), 1.4f, Color.White);
        }
    }

    static float Clamp01(float v) => Math.Clamp(v, 0, 1);
    void Rabbit()
    {
        Vector2 offset = new(0, g.Camera);
        var pos = g.Feet - offset;
        if (g.State == Phase.Ready)
        {
            float h = 1 + .045f * Sin(g.Time * 7) - .25f * Max(0, 1 - g.Age * 10);
            float alpha = g.Immunity > 0 && (int)(g.Time * 16) % 2 != 0 ? .4f : 1;
            Sprite("icon", pos.X, pos.Y, (g.Side == Lane.Left ? 36 : -36) / h, 33 * h, alpha, 0, new(18 / h, 29 * h));
            return;
        }
        Vector2 dir = Vector2.UnitY, head = pos - new Vector2(0, 10);
        if (g.State == Phase.Jump && !g.Straight)
        {
            float t = g.Progress;
            Vector2 prev = head, normal = default;
            // Keep the ribbon in world space as the camera catches up.
            for (int j = 1; j <= 72; j++)
            {
                float u = Max(0, t - j * .0095f);
                var pt = g.Arc(u) - offset - new Vector2(0, 10);
                if (Vector2.DistanceSquared(prev, pt) < .001f) break;
                var tangent = Vector2.Normalize(pt - prev);
                var edge = new Vector2(-tangent.Y, tangent.X) * 8;
                if (j == 1)
                {
                    dir = -tangent;
                    normal = edge;
                }
                var color = Fade(Bun, Clamp01((.64f - t + u) * 3));
                DrawTriangle(prev + normal, pt + edge, pt - edge, color);
                DrawTriangle(prev + normal, pt - edge, prev - normal, color);
                if (u == 0) DrawCircleV(pt, 8, color);
                normal = edge;
                prev = pt;
                if (u == 0) break;
            }
        }
        else
        {
            float length = 48;
            if (g.State == Phase.Jump)
            {
                dir = -Vector2.UnitY;
                length = Max(0, g.Origin.Y - g.Feet.Y) * Clamp01((1 - g.Progress) * 2.5f);
            }
            var tail = head - dir * length;
            if (length > 0) DrawLineEx(head, tail, 16, Bun);
            DrawCircleV(tail, 8, Bun);
        }
        DrawCircleV(head, 9, Bun);
        for (int s = -1; s <= 1; s += 2)
        {
            var n = new Vector2(-dir.Y, dir.X) * s;
            var ear = head - dir * 16 + n * 10;
            DrawLineEx(head - dir * 4 + n * 4, ear, 5, Ink);
            DrawLineEx(head - dir * 4 + n * 4, ear, 3, Bun);
            DrawCircleV(head + dir * 3 + n * 3.5f, 3.5f, Color.White);
            DrawCircleV(head + dir * 4.5f + n * 3.5f, 2.2f, Ink);
        }
        DrawCircleV(head + dir * 8, 1.7f, Ink);
    }

    void Lava()
    {
        float surface = g.Lava - g.Camera;
        if (surface > 610) return;
        Color red = new(236, 8, 0, 255), yellow = new(255, 186, 15, 255);
        for (int j = 0; j < 119; j++)
        {
            int y = (int)(surface + Sin(g.Time * 5 + j * .11f) * 3 + Cos(j * .16f - g.Time * 7) * 2);
            DrawRectangleGradientV(41 + j * 2, y, 2, 72, red, yellow);
            if (y + 72 < 568) DrawRectangle(41 + j * 2, y + 72, 2, 568 - y - 72, yellow);
        }
        for (int j = 0; j < 12; j++)
        {
            float t = (g.Time * 1.7f + j * .37f) % 1;
            DrawCircleV(new(47 + j * 20, surface - 72 * t * (1 - t)), 3 * (1 - t), red);
        }
    }
}
