using System.Globalization;
using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

/// <summary>Drawing in game units: one packed sprite sheet, tiled surfaces, ribbons and inked text.</summary>
sealed class Kit : IDisposable
{
    public readonly record struct Sprite(Rectangle Source, float W, float H);
    public static readonly Color Ink = new(26, 11, 30, 255), Cream = new(255, 244, 224, 255), Gold = new(255, 208, 74, 255),
        Red = new(255, 77, 92, 255), Sky = new(140, 228, 255, 255);

    /// <summary>Screen pixels to a page pixel in the browser, and the smallest text that stays readable at the current size.</summary>
    public static float Sharp = 1, Least;

    readonly Dictionary<string, Sprite> sprites = [];
    readonly Texture2D atlas;
    public readonly Texture2D Logo, Blank;
    readonly Type type = new();
    /// <summary>The everyday sprites, looked up once.</summary>
    public readonly Sprite Halo, Dot, Star, Strip;

    public Kit()
    {
        atlas = Surface("atlas", false);
        Logo = Surface("logo", false);
        foreach (string line in LoadFileText_("assets/gfx/atlas.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = line.Split(' ');
            float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
            sprites.Add(p[0], new(new(F(1), F(2), F(3), F(4)), F(3) / F(5), F(4) / F(5)));
        }
        var image = GenImageColor(1, 1, Color.White);
        Blank = LoadTextureFromImage(image);
        UnloadImage(image);
        (Halo, Dot, Star, Strip) = (sprites["glow"], sprites["dot"], sprites["star"], sprites["line"]);
        // Plain shapes borrow a white patch of the sheet, so they join the same batch as the sprites.
        SetShapesTexture(atlas, new(Dot.Source.X + Dot.Source.Width / 2 - 1, Dot.Source.Y + Dot.Source.Height / 2 - 1, 2, 2));
    }

    static string LoadFileText_(string path) => File.ReadAllText(path);

    public static Texture2D Surface(string name, bool repeat)
    {
        var tex = LoadTexture($"assets/gfx/{name}.png");
        GenTextureMipmaps(ref tex);
        SetTextureFilter(tex, tex.Mipmaps > 1 ? TextureFilter.Trilinear : TextureFilter.Bilinear);
        SetTextureWrap(tex, repeat ? TextureWrap.Repeat : TextureWrap.Clamp);
        return tex;
    }

    public Sprite this[string name] => sprites[name];

    /// <summary>Draw a sprite with its anchor (0..1 across each side) at a point. A negative width flips it.</summary>
    public void Draw(in Sprite s, Vector2 at, Vector2 anchor, Vector2 scale, float degrees, Color tint)
    {
        float w = s.W * MathF.Abs(scale.X), h = s.H * scale.Y;
        var src = s.Source;
        if (scale.X < 0) { src.Width = -src.Width; anchor.X = 1 - anchor.X; }
        DrawTexturePro(atlas, src, new(at.X, at.Y, w, h), new(anchor.X * w, anchor.Y * h), degrees, tint);
    }
    public void Draw(string name, Vector2 at, float scale = 1, float degrees = 0, float alpha = 1) =>
        Draw(sprites[name], at, new(.5f), new(scale), degrees, Fade(Color.White, alpha));
    public void Draw(in Sprite s, Vector2 at, float scale = 1, float degrees = 0, float alpha = 1) =>
        Draw(s, at, new(.5f), new(scale), degrees, Fade(Color.White, alpha));
    public void Put(in Sprite s, Vector2 at, Vector2 anchor, Vector2 scale, float degrees = 0, float alpha = 1) =>
        Draw(s, at, anchor, scale, degrees, Fade(Color.White, alpha));
    public void Tint(in Sprite s, Vector2 at, float scale, Color color, float degrees = 0) =>
        Draw(s, at, new(.5f), new(scale), degrees, color);
    public void Put(string name, Vector2 at, Vector2 anchor, Vector2 scale, float degrees = 0, float alpha = 1) =>
        Draw(sprites[name], at, anchor, scale, degrees, Fade(Color.White, alpha));
    public void Tint(string name, Vector2 at, float scale, Color color, float degrees = 0) =>
        Draw(sprites[name], at, new(.5f), new(scale), degrees, color);

    /// <summary>Part of a sprite, for shattering things into the pieces they were drawn with.</summary>
    public Sprite Slice(string name, int index, int count)
    {
        var s = sprites[name];
        float w = s.Source.Width / count;
        return new(new(s.Source.X + w * index, s.Source.Y, w, s.Source.Height), s.W / count, s.H);
    }

    /// <summary>A soft additive light. Call between BeginBlendMode(Additive) and EndBlendMode.</summary>
    public void Glow(Vector2 at, float radius, Color color, float strength = 1) =>
        Draw(Halo, at, new(.5f), new(radius / 16), 0, Fade(color, Math.Clamp(strength, 0, 1)));

    /// <summary>
    /// Bend a strip of the atlas along a path. The strip runs across the body, so outline, highlight
    /// and shading all follow the curve in a single draw call.
    /// </summary>
    public void Ribbon(in Sprite strip, ReadOnlySpan<Vector2> path, float width, float alpha = 1, Color? color = null, bool repeat = false)
    {
        if (path.Length < 2) return;
        var s = strip.Source;
        float u0 = s.X / atlas.Width, u1 = (s.X + s.Width) / atlas.Width, v = (s.Y + s.Height / 2) / atlas.Height, reach = repeat ? (s.Height / 2 - 2) / atlas.Height : 0;
        Rlgl.SetTexture(atlas.Id);
        Rlgl.Begin(DrawMode.Quads);
        var c = color ?? Color.White;
        var tint = Fade(c, c.A / 255f * alpha);
        Rlgl.Color4ub(tint.R, tint.G, tint.B, tint.A);
        Vector2 Side(ReadOnlySpan<Vector2> p, int i)
        {
            var d = p[Math.Min(p.Length - 1, i + 1)] - p[Math.Max(0, i - 1)];
            float l = d.Length();
            return l < .001f ? new(width / 2, 0) : new Vector2(-d.Y, d.X) / l * (width / 2);
        }
        for (int i = 1; i < path.Length; i++)
        {
            Vector2 a = Side(path, i - 1), b = Side(path, i);
            // A repeating strip runs down and back up the sprite, so its pattern joins at every step.
            float v0 = i % 2 == 0 ? v - reach : v + reach, v1 = i % 2 == 0 ? v + reach : v - reach;
            void V(float u, float w, Vector2 p) { Rlgl.TexCoord2f(u, w); Rlgl.Vertex2f(p.X, p.Y); }
            V(u0, v0, path[i - 1] - a);
            V(u1, v0, path[i - 1] + a);
            V(u1, v1, path[i] + b);
            V(u0, v1, path[i] - b);
        }
        Rlgl.End();
        Rlgl.SetTexture(0);
    }

    /// <summary>A line with soft edges. Render textures have no multisampling, so plain lines look jagged.</summary>
    public void Line(Vector2 a, Vector2 b, float width, Color color) => Ribbon(Strip, [a, b], width * 1.35f, 1, color);

    /// <summary>A repeating surface whose top and bottom edges can fade, so areas melt into each other.</summary>
    public static void Tile(Texture2D tex, float left, float right, float top, float bottom, float tile, float scroll,
        bool flip = false, float alphaTop = 1, float alphaBottom = 1, Color? tint = null)
    {
        if (bottom <= top) return;
        var c = tint ?? Color.White;
        // Stay clear of the side edges, which would otherwise wrap around when filtered.
        const float inset = .012f;
        float u0 = flip ? 1 - inset : inset, u1 = flip ? inset : 1 - inset, v0 = (top + scroll) / tile, v1 = (bottom + scroll) / tile;
        float whole = MathF.Floor(v0);
        v0 -= whole;
        v1 -= whole;
        byte a0 = (byte)(alphaTop * c.A), a1 = (byte)(alphaBottom * c.A);
        Rlgl.SetTexture(tex.Id);
        Rlgl.Begin(DrawMode.Quads);
        Rlgl.Color4ub(c.R, c.G, c.B, a0);
        Rlgl.TexCoord2f(u0, v0); Rlgl.Vertex2f(left, top);
        Rlgl.Color4ub(c.R, c.G, c.B, a1);
        Rlgl.TexCoord2f(u0, v1); Rlgl.Vertex2f(left, bottom);
        Rlgl.TexCoord2f(u1, v1); Rlgl.Vertex2f(right, bottom);
        Rlgl.Color4ub(c.R, c.G, c.B, a0);
        Rlgl.TexCoord2f(u1, v0); Rlgl.Vertex2f(right, top);
        Rlgl.End();
        Rlgl.SetTexture(0);
    }

    public float Measure(ReadOnlySpan<char> text, float size, bool small = false) => type.Width(text, Math.Max(size, Least), small);

    /// <summary>Text centred on a point, or aligned to it: 0 left, .5 centre, 1 right.</summary>
    public void Text(ReadOnlySpan<char> text, float x, float y, float size, Color color, float align = .5f, bool small = false, float outline = 0)
    {
        size = Math.Max(size, Least);
        type.Draw(text, new(x - type.Width(text, size, small) * align, y - size / 2), size, color, Fade(Ink, color.A / 255f), outline, small);
    }

    /// <summary>A number, written without making a string for it.</summary>
    public void Number(int value, float x, float y, float size, Color color, float align = .5f, float outline = 0, char before = '\0')
    {
        Span<char> text = stackalloc char[16];
        int from = before == '\0' ? 0 : 1;
        text[0] = before;
        value.TryFormat(text[from..], out int used, default, CultureInfo.InvariantCulture);
        Text(text[..(from + used)], x, y, size, color, align, outline: outline);
    }

    public static Color Mix(Color a, Color b, float t) => new(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)(a.A + (b.A - a.A) * t));

    public void Dispose()
    {
        UnloadTexture(atlas);
        UnloadTexture(Logo);
        UnloadTexture(Blank);
        type.Dispose();
    }
}
