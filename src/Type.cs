using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;
using static Raylib_cs.Raylib;

/// <summary>
/// Lettering from one baked sheet that already holds the ink around each glyph, at a few thicknesses.
/// Outlined text is then two quads a letter, and drawing it makes no garbage.
/// </summary>
sealed class Type : IDisposable
{
    const int Size = 88, Sheet = 2048, Letters = 99;
    /// <summary>Baked ink thickness, as a share of the text size. Zero is the plain letter.</summary>
    static readonly float[] Inks = [0, .042f, .058f, .075f, .1f];
    static readonly int[] Codes = [.. Enumerable.Range(32, 95), 'é', '×', '•', '–'];

    readonly record struct Glyph(Rectangle Source, float X, float Y, float Advance);
    readonly Glyph[] glyphs = new Glyph[2 * 5 * Letters];
    readonly Texture2D sheet;

    public Type()
    {
        sheet = Kit.Surface("type", false);
        int n = 0;
        foreach (var line in File.ReadLines("assets/gfx/type.txt"))
        {
            var p = line.Split(' ');
            float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
            glyphs[n++] = new(new(F(0), F(1), F(2), F(3)), F(4), F(5), F(6));
        }
    }

    static int Letter(char c) => c switch { >= ' ' and <= '~' => c - ' ', 'é' => 95, '×' => 96, '•' => 97, '–' => 98, _ => '?' - ' ' };

    public float Width(ReadOnlySpan<char> text, float size, bool small)
    {
        float w = 0;
        int face = small ? 5 * Letters : 0;
        foreach (char c in text) w += glyphs[face + Letter(c)].Advance;
        return w * size / Size;
    }

    public void Draw(ReadOnlySpan<char> text, Vector2 at, float size, Color color, Color ink, float outline, bool small)
    {
        int face = small ? 5 * Letters : 0;
        if (outline > 0)
        {
            int best = 1;
            for (int i = 2; i < Inks.Length; i++) if (MathF.Abs(Inks[i] - outline / size) < MathF.Abs(Inks[best] - outline / size)) best = i;
            Run(text, at, size, ink, face + best * Letters);
        }
        Run(text, at, size, color, face);
    }

    void Run(ReadOnlySpan<char> text, Vector2 at, float size, Color color, int set)
    {
        float k = size / Size;
        foreach (char c in text)
        {
            ref readonly var g = ref glyphs[set + Letter(c)];
            if (c != ' ') DrawTexturePro(sheet, g.Source, new(at.X + g.X * k, at.Y + g.Y * k, g.Source.Width * k, g.Source.Height * k), Vector2.Zero, 0, color);
            at.X += g.Advance * k;
        }
    }

    public void Dispose() => UnloadTexture(sheet);

    // ----- Baking (--bake) -----

    /// <summary>Developer tool: draw every letter and its ink into assets/gfx/type.png.</summary>
    public static unsafe void Bake(string folder)
    {
        var pixels = new byte[Sheet * Sheet];
        var cells = new List<(int Slot, int W, int H, byte[] Data, float X, float Y, float Advance)>();
        for (int f = 0; f < 2; f++)
        {
            var font = LoadFontEx(Path.Combine(folder, f == 0 ? "Lilita.ttf" : "Outfit.ttf"), Size, Codes, Letters);
            for (int i = 0; i < Letters; i++)
            {
                var g = font.Glyphs[i];
                int gw = g.Image.Width, gh = g.Image.Height;
                var colors = LoadImageColors(g.Image);
                var plain = new byte[gw * gh];
                for (int p = 0; p < plain.Length; p++) plain[p] = colors[p].A;
                UnloadImageColors(colors);
                float advance = g.AdvanceX > 0 ? g.AdvanceX : gw;
                for (int k = 0; k < Inks.Length; k++)
                {
                    // Only the headline face is ever inked heavily; the small face has one thickness.
                    float r = f == 1 && k > 0 ? .075f * Size : Inks[k] * Size;
                    int up = (int)MathF.Ceiling(r), down = (int)MathF.Ceiling(r * 1.55f), w = gw + 2 * up, h = gh + up + down;
                    var data = new byte[w * h];
                    if (k == 0) data = plain;
                    else if (f == 1 && k > 1) { cells.Add((5 * Letters + k * Letters + i, 0, 0, [], g.OffsetX - up, g.OffsetY - up, advance)); continue; }
                    else for (int a = 0; a < 65; a++)
                    {
                        // Two rings and the middle fill the shape. The lower edge is heavier, like a cast shadow.
                        float reach = a == 64 ? 0 : a < 32 ? r : r * .5f, turn = a * MathF.Tau / 32;
                        float sin = MathF.Sin(turn), dx = up + MathF.Cos(turn) * reach, dy = up + (sin + .55f * MathF.Max(0, sin)) * reach;
                        int x0 = (int)dx, y0 = (int)dy;
                        float fx = dx - x0, fy = dy - y0;
                        for (int y = 0; y <= gh; y++)
                            for (int x = 0; x <= gw; x++)
                            {
                                if (x + x0 >= w || y + y0 >= h) continue;
                                float P(int px, int py) => px < 0 || py < 0 || px >= gw || py >= gh ? 0 : plain[py * gw + px];
                                float v = (P(x, y) * (1 - fx) + P(x - 1, y) * fx) * (1 - fy) + (P(x, y - 1) * (1 - fx) + P(x - 1, y - 1) * fx) * fy;
                                ref byte to = ref data[(y + y0) * w + x + x0];
                                if (v > to) to = (byte)v;
                            }
                    }
                    cells.Add(((f * 5 + k) * Letters + i, w, h, data, g.OffsetX - (k == 0 ? 0 : up), g.OffsetY - (k == 0 ? 0 : up), advance));
                }
            }
            UnloadFont(font);
        }
        const int gap = 5;
        int cx = gap, cy = gap, shelf = 0;
        var lines = new string[2 * 5 * Letters];
        foreach (var c in cells.OrderByDescending(c => c.H))
        {
            if (cx + c.W + gap > Sheet) (cx, cy, shelf) = (gap, cy + shelf + gap, 0);
            if (cy + c.H + gap > Sheet) throw new InvalidOperationException("The letter sheet is full");
            for (int y = 0; y < c.H; y++) Array.Copy(c.Data, y * c.W, pixels, (cy + y) * Sheet + cx, c.W);
            lines[c.Slot] = string.Create(CultureInfo.InvariantCulture, $"{cx} {cy} {c.W} {c.H} {c.X} {c.Y} {c.Advance}");
            cx += c.W + gap;
            shelf = Math.Max(shelf, c.H);
        }
        // Small letters share their single ink between every thickness.
        for (int i = 0; i < Letters; i++) for (int k = 2; k < 5; k++) lines[(5 + k) * Letters + i] = lines[6 * Letters + i];
        var both = new byte[Sheet * Sheet * 2];
        for (int i = 0; i < pixels.Length; i++) (both[i * 2], both[i * 2 + 1]) = (255, pixels[i]);
        fixed (byte* data = both)
            ExportImage(new Image { Data = data, Width = Sheet, Height = Sheet, Mipmaps = 1, Format = PixelFormat.UncompressedGrayAlpha }, Path.Combine(folder, "gfx", "type.png"));
        File.WriteAllLines(Path.Combine(folder, "gfx", "type.txt"), lines);
        Console.WriteLine($"Letter sheet used {cy + shelf} of {Sheet}");
    }
}
