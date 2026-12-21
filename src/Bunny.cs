using System.Numerics;
using Raylib_cs;
using static System.MathF;

/// <summary>
/// The rabbit's body language: a squashy sitting pose, and an elastic body that stretches along its real
/// flight path and snaps back on landing. Ears and eyes have their own springs.
/// </summary>
sealed class Bunny(Kit kit)
{
    readonly Vector2[] trail = new Vector2[128];
    readonly Vector2[] path = new Vector2[30];
    readonly Kit.Sprite[] ears = Each(kit, "ear"), bodies = Each(kit, "body"), rears = Each(kit, "rear"), heads = Each(kit, "head"), skins = Each(kit, "skin");
    readonly Kit.Sprite eye = kit["eye"], pupil = kit["pupil"], shut = kit["blink"], crown = kit["crown"], leaf = kit["leaf"];
    int length;
    float squash, squashSpeed, ear, earSpeed, blink = 2, look;
    Phase last = Phase.Drop;
    int lastTicks;
    public Vector2 Head { get; private set; }

    public void Reset() { length = 0; squash = squashSpeed = ear = earSpeed = 0; last = Phase.Drop; }

    /// <summary>Call after every simulation step so the body follows exactly where the rabbit has been.</summary>
    public void Step(RunState s)
    {
        if (s.Phase != last || s.Ticks < lastTicks || (s.Phase == Phase.Jump && s.Age <= Climb.Tick * 1.5f))
        {
            bool airborne = s.Phase is Phase.Jump or Phase.Fall or Phase.Rocket;
            // A hit or a rocket keeps the tail it already had, so the body bends instead of popping.
            if (!airborne || last == Phase.Ready || last == Phase.Drop || s.Phase == Phase.Jump) length = 0;
            if (s.Phase == Phase.Ready && last != Phase.Ready) squashSpeed = last == Phase.Fall ? -17 : -12;
            last = s.Phase;
        }
        lastTicks = s.Ticks;
        if (length == trail.Length) { Array.Copy(trail, 1, trail, 0, length - 1); length--; }
        trail[length++] = s.Feet;
    }

    public void Update(float dt, float time)
    {
        dt = Min(dt, .033f);
        squashSpeed += (-squash * 520 - squashSpeed * 19) * dt;
        squash += squashSpeed * dt;
        earSpeed += ((-squash * 95 - ear) * 260 - earSpeed * 11) * dt;
        ear += earSpeed * dt;
        blink -= dt;
        if (blink < -.12f) blink = 1.2f + 2.4f * (Sin(time * 7.7f) * .5f + .5f);
        look = Sin(time * .9f) > .6f ? 1 : 0;
    }

    static Kit.Sprite[] Each(Kit kit, string part) => [.. Enumerable.Range(0, Burrow.Skins.Length).Select(i => kit[part + i])];

    static float Degrees(float r) => r * 180 / PI;

    public void Draw(Climb g, Vector2 feet, int skin, float time)
    {
        var s = g.S;
        bool blinking = s.Ticks < s.ImmuneEnd && s.Phase != Phase.Rocket && (int)(time * 18) % 2 == 0;
        float alpha = blinking ? .45f : 1;
        if (s.Phase == Phase.Ready)
        {
            float left = s.At(s.Row) is { } f ? g.Remaining(f, g.Standing(f)) : 1;
            float lean = left < .4f ? Sin(time * 60) * (1 - left / .4f) * 2.4f : 0;
            Sit(feet, skin, s.Feet.X < 160 ? 1 : -1, 1, time, alpha, lean, left < .35f);
            Head = feet - new Vector2(0, 16);
            return;
        }
        Fly(s, feet, skin, time, alpha);
    }

    /// <summary>The resting pose, also used large in the menus.</summary>
    public void Sit(Vector2 feet, int skin, float facing, float size, float time, float alpha = 1, float lean = 0, bool scared = false)
    {
        float breathe = Sin(time * 5) * .022f, tall = 1 + squash * .75f + breathe;
        var scale = new Vector2(facing / Max(.6f, tall), Max(.5f, tall)) * size;
        Vector2 P(float x, float y) => feet + new Vector2(x * scale.X, y * scale.Y);
        // Ears hang from the back of the head and lag behind every movement.
        for (int i = 0; i < 2; i++)
        {
            float tilt = (i == 0 ? -20 : 4) + ear * (i == 0 ? 1 : .8f) + Sin(time * 2.1f + i) * 2 + (scared ? -34 : 0);
            kit.Put(ears[skin], P(i == 0 ? -2 : 5, -24), new(.5f, .9f), new Vector2(facing * .92f, 1) * size, facing * (tilt + lean), alpha);
        }
        kit.Put(bodies[skin], feet, new(.46f, 37.6f / 40), scale, lean, alpha);
        for (int i = 0; i < 2; i++)
        {
            var at = P(i == 0 ? 8.5f : 16.5f, -16.5f);
            if (blink < 0 && !scared) { kit.Put(shut, at, new(.5f), new Vector2(facing, 1) * size * .8f, 0, alpha); continue; }
            float big = (scared ? 1.12f : .95f) * size;
            kit.Put(eye, at, new(.5f), new Vector2(i == 0 ? big : big * .86f, big), 0, alpha);
            kit.Put(pupil, at + new Vector2(facing * (1.3f + look), scared ? 1.6f : look * -1.4f) * size, new(.5f), new Vector2(big) * (scared ? .7f : 1), 0, alpha);
        }
        if (skin == 7) kit.Put(crown, P(3, -30), new(.5f, .8f), new Vector2(facing, 1) * size * .8f, facing * (6 + ear * .3f), alpha);
        if (skin == 3) kit.Put(leaf, P(2, -28), new(.5f, .95f), new Vector2(facing, 1) * size * .9f, facing * ear * .6f, alpha);
    }

    void Fly(RunState s, Vector2 feet, int skin, float time, float alpha)
    {
        const float lift = 11;
        // Jumping on the very first frame of a climb leaves no path yet.
        if (length == 0) trail[length++] = s.Feet;
        // The tail leaves late and arrives in a hurry, which is where the elastic snap comes from.
        float from;
        if (s.Phase == Phase.Jump)
        {
            float t = Min(1, s.Age / s.Duration);
            from = (length - 1) * Pow(t, 2.7f);
            if (s.TargetRow > s.Row + 1) from = Max(from, length - 34);
        }
        else from = Max(0, length - 1 - (s.Phase == Phase.Rocket ? 13 : s.Phase == Phase.Drop ? 9 : 12));
        int n = 0;
        for (int i = 0; i < path.Length - 1; i++)
        {
            float at = from + (length - 1 - from) * i / (path.Length - 1f);
            int k = (int)at;
            var p = Vector2.Lerp(trail[Math.Clamp(k, 0, length - 1)], trail[Math.Clamp(k + 1, 0, length - 1)], at - k) - new Vector2(0, lift);
            if (n == 0 || Vector2.DistanceSquared(p, path[n - 1]) > 1.2f) path[n++] = p;
        }
        var head = feet - new Vector2(0, lift);
        if (n == 0 || Vector2.DistanceSquared(head, path[n - 1]) > .3f) path[n++] = head;
        else path[n - 1] = head;
        var fallback = s.Phase is Phase.Fall or Phase.Drop ? Vector2.UnitY : -Vector2.UnitY;
        Vector2 dir = n > 2 ? path[n - 1] - path[n - 3] : fallback, back = n > 2 ? path[2] - path[0] : fallback;
        dir = dir.Length() < .5f ? fallback : Vector2.Normalize(dir);
        back = back.Length() < .5f ? dir : Vector2.Normalize(back);
        float total = 0;
        for (int i = 1; i < n; i++) total += Vector2.Distance(path[i], path[i - 1]);
        float thin = 1 - Min(.3f, total / 520);
        float turn = Degrees(Atan2(dir.X, -dir.Y)), tail = Degrees(Atan2(back.X, -back.Y));
        kit.Put(rears[skin], path[0], new(.5f, 7f / 32), new(thin), tail, alpha);
        kit.Ribbon(skins[skin], path.AsSpan(0, n), 24 * thin, alpha);
        var side = new Vector2(-dir.Y, dir.X);
        for (int i = -1; i <= 1; i += 2)
            kit.Put(ears[skin], head + dir * 7 + side * i * 6, new(.5f, .9f), new(.95f), turn + i * (128 + 14 * Sin(time * 34 + i)), alpha);
        kit.Put(heads[skin], head, new(.5f, 21f / 40 + .16f), new(1), turn, alpha);
        for (int i = -1; i <= 1; i += 2)
        {
            var at = head + dir * 13.5f + side * i * 5.4f;
            kit.Put(eye, at, new(.5f), new(.82f), turn, alpha);
            kit.Put(pupil, at + dir * 1.6f, new(.5f), new(.78f), 0, alpha);
        }
        if (skin == 7) kit.Put(crown, head + dir * 20, new(.5f, .8f), new(.75f), turn, alpha);
        if (skin == 3) kit.Put(leaf, head + dir * 19, new(.5f, .95f), new(.85f), turn, alpha);
        Head = head + dir * 8;
    }
}
