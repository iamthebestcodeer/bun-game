using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

/// <summary>Chunky buttons that work the same with a mouse, a finger, keys or a gamepad.</summary>
sealed class Ui(Kit kit)
{
    readonly List<(string Id, Rectangle Box)> now = [], before = [];
    readonly Dictionary<string, float> warmth = [];
    string focus = "";
    Vector2 lastMouse;
    bool pressed;
    float dt;
    public Vector2 Mouse;
    public bool Tap, Confirm, Keys;
    public int X, Y;
    public Action<string> Sound = _ => { };

    public void Begin(float seconds)
    {
        dt = seconds;
        before.Clear();
        before.AddRange(now);
        now.Clear();
        pressed = false;
        if (X != 0 || Y != 0 || Confirm) Keys = true;
        if (Tap || Vector2.Distance(Mouse, lastMouse) > 1) Keys = false;
        lastMouse = Mouse;
        if (X != 0 || Y != 0) Walk();
    }

    /// <summary>Forget the selection when a new screen opens.</summary>
    public void Open(string first) { focus = first; before.Clear(); now.Clear(); }

    void Walk()
    {
        int at = before.FindIndex(b => b.Id == focus);
        if (at < 0) { if (before.Count > 0) focus = before[0].Id; return; }
        var from = Middle(before[at].Box);
        string best = "";
        float score = float.MaxValue;
        foreach (var (id, box) in before)
        {
            var d = Middle(box) - from;
            float along = d.X * X + d.Y * Y, across = MathF.Abs(d.X * Y) + MathF.Abs(d.Y * X);
            if (id == focus || along < 4) continue;
            if (along + across * 2.2f < score) (score, best) = (along + across * 2.2f, id);
        }
        if (best == "") return;
        focus = best;
        Sound("tick");
    }

    static Vector2 Middle(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>Track focus for a region and report whether it was pressed.</summary>
    public bool Area(string id, Rectangle box, out float warm)
    {
        now.Add((id, box));
        bool over = !Keys && CheckCollisionPointRec(Mouse, box);
        if (over && focus != id) { focus = id; Sound("tick"); }
        bool lit = Keys ? focus == id : over;
        warm = warmth.GetValueOrDefault(id);
        warmth[id] = warm += ((lit ? 1 : 0) - warm) * (1 - MathF.Exp(-18 * dt));
        bool hit = !pressed && ((Tap && over) || (Confirm && Keys && focus == id));
        pressed |= hit;
        return hit;
    }

    public static void Pill(Rectangle r, float round, Color color) =>
        DrawRectangleRounded(r, Math.Clamp(2 * round / Math.Min(r.Width, r.Height), 0, 1), 10, color);
    static Rectangle Grow(Rectangle r, float by) => new(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by);

    public static readonly Color Orange = new(255, 122, 56, 255), Violet = new(108, 78, 176, 255), Green = new(88, 186, 98, 255), Grey = new(92, 84, 112, 255);

    /// <summary>A moulded block of colour with a lip underneath, which sinks when it is about to be pressed.</summary>
    public void Block(Rectangle box, Color color, float warm = 0, float round = 13)
    {
        var r = Grow(box, warm * 2);
        if (warm > .02f) Pill(Grow(new(r.X, r.Y, r.Width, r.Height + 4), 4.5f), round + 5, Fade(Kit.Cream, warm));
        Pill(Grow(new(r.X, r.Y, r.Width, r.Height + 4), 2.2f), round + 2, Kit.Ink);
        Pill(new(r.X, r.Y + 4, r.Width, r.Height), round, Kit.Mix(color, Kit.Ink, .45f));
        Pill(r, round, Kit.Mix(color, Color.White, warm * .12f));
        Pill(new(r.X + 5, r.Y + 3, r.Width - 10, Math.Min(7, r.Height * .25f)), 4, Fade(Color.White, .24f));
    }

    public bool Button(string id, Rectangle box, string label, string? icon = null, Color? color = null, float size = 18, bool enabled = true, string? note = null)
    {
        bool hit = Area(id, box, out float warm);
        Block(box, enabled ? color ?? Violet : Grey, warm);
        float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
        if (label == "" && icon != null) kit.Draw("i_" + icon, new(cx, cy), Math.Min(1, box.Height / 34) * (1 + warm * .08f));
        else
        {
            float w = kit.Measure(label, size).X, pad = icon == null ? 0 : size + 6, x = cx - (w + pad) / 2;
            float ty = note == null ? cy : cy - 6;
            if (icon != null) kit.Draw("i_" + icon, new(x + size / 2, ty), size / 21);
            kit.Text(label, x + pad, ty, size, Fade(Color.White, enabled ? 1 : .6f), 0, outline: 1.3f);
            if (note != null) kit.Text(note, cx, cy + size * .62f, 11.5f, Fade(Color.White, .9f), small: true);
        }
        if (hit) Sound(enabled ? "ok" : "deny");
        return hit && enabled;
    }

    public void Panel(Rectangle r, float alpha = .93f)
    {
        Pill(Grow(r, 2.4f), 18, Fade(new Color(126, 98, 190, 255), alpha));
        Pill(r, 16, Fade(new Color(30, 18, 50, 255), alpha));
    }
}
