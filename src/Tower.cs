using static System.MathF;

enum Kind : byte { None, Solid, Brittle, Spring, Spikes, Phase, Glider, Thorn }
enum Foe : byte { None, Bat, Ghost, Spider, Toad, Icicle, Wheel }
enum Item : byte { None, Carrot, Gold, Bubble, Rocket, Frost, Magnet, Random }
[Flags] enum Lane { None, Left, Right, Both = Left | Right }

/// <summary>One storey of the shaft. Everything here is saved with the run.</summary>
sealed class Floor
{
    public int Row;
    public Kind Left, Right;
    public Item LeftItem, RightItem;
    public Foe Foe;
    public Lane FoeSide;
    public float Offset;
    public int LeftEnd, RightEnd; // Tick when a touched ledge breaks. Zero means untouched.
    public Kind LeftWas, RightWas; // What a broken ledge grows back into.
    public int LeftBack, RightBack; // Tick when it does.
    public int Trigger;           // Tick when an icicle started to shake.

    public Kind Kind(Lane side) => side == Lane.Left ? Left : Right;
    public Item Item(Lane side) => side == Lane.Left ? LeftItem : RightItem;
    public int End(Lane side) => side == Lane.Left ? LeftEnd : RightEnd;
    public void SetKind(Lane side, Kind kind) { if (side == Lane.Left) Left = kind; else Right = kind; }
    public void SetItem(Lane side, Item item) { if (side == Lane.Left) LeftItem = item; else RightItem = item; }
    public void SetEnd(Lane side, int end) { if (side == Lane.Left) LeftEnd = end; else RightEnd = end; }
    public Kind Was(Lane side) => side == Lane.Left ? LeftWas : RightWas;
    public int Back(Lane side) => side == Lane.Left ? LeftBack : RightBack;
    public void SetBack(Lane side, Kind was, int tick) { if (side == Lane.Left) (LeftWas, LeftBack) = (was, tick); else (RightWas, RightBack) = (was, tick); }
    public Floor Clone() => (Floor)MemberwiseClone();
}

/// <summary>What an area is made of. Where it goes is up to the map.</summary>
sealed record Biome(string Name, string[] Easy, string[] Hard);

/// <summary>
/// Builds the tower out of hand-written phrases rather than coin flips.
/// A row is two lanes, each a ledge and an optional pickup, then an optional foe.
///   . gap  = ledge  ~ brittle  ^ spring  x spikes  p phasing  g glider  t thorns
///   c carrot  G golden carrot  P power-up
///   b bat  h ghost  s spider  o/O toad left/right  i/I icicle left/right  w firewheel
/// Rows read from bottom to top. Phrases are mirrored at random.
/// </summary>
static class Tower
{
    public const int Surface = 300;

    public static readonly Biome[] Biomes =
    [
        new("Mossy Hollow",
            ["=. =. .= =c.", "=. .= =. .=c", "=. =. =c. .= .=c .=", "=c= .= =. =c.", "==b =. .=c", ".= ==b =. =c.", "=c. .= .= =."],
            ["=t .= =c.", "==b .= .=c ==b =.", "=. t= =c. .=", "=Gt ==b .= =c.", "~= =. .=c =.", ".= =t =. t= .=c", "==O .= =c. ==b"]),
        new("Ghostlight Caverns",
            ["=. .= =c= ==h =.", "==h .= .=c", "p. .= =c.", "=. ==h =c. .=", ".= .p .= =c.", "=c. .=c =. ==b"],
            ["p. .p =c.", "==h .= p. =c.", "=t ==h .=c =.", "==b .= ==h =c.", "pG= .p =.", ".= t= p. ==h .=c", "~c. .= ==h .=", "=t t= =t .=c"]),
        new("Glowcap Grotto",
            ["^. == ==c == =c.", "==s =. .=c", ".= ==s =c. =.", "==O .= =c.", "=. ^. == == ==c .=", ".= =c. ==s .=c"],
            ["==O ==s =c.", "==s .= ==o =c.", "^. == == GG .=", "=t ==O .=c =.", "~. ==s .~ =c.", "=. ^t == =t =c= .=", "==o .= ==O =. =c.", "==b ==s =c. .="]),
        new("Frostfang Pass",
            ["=. =.i .= =c.", "g. =c= .=", "~. .~ =c.", ".= ==i =. .=c", "=. g. ==c =.", "~= =. ==I .=c"],
            ["~. ~. .~ .=c", "=.i ==I .= =c.", "g. .= g. ==c", "==h ~. .= =c.", ".~ g. ==i .=c", "=t ~= t= =c.", "g. =G= ==I =.", "==s ==i =c. .~"]),
        new("Ember Forge",
            ["==w =. .=c", "x= .= =c.", "=. xx =c= .=", ".= ==w =c. =.", "=x =. ==w .=c", "~= =. xx =c."],
            ["==w .= ==w =c.", "xx =. .x =c.", "=t xx t= .=c", "x= ==w .~ =c.", "==o ==w =. .=c", "~. xx .~ =c=", "==b x= ==w =G.", "^. == xx xc= .="]),
        new("The Open Sky",
            ["g. =c= .=", "^. == ==c ==c =c.", "~. .~ =c. .=", "==h p. .=c", "==b g. =c= =."],
            ["g. g. ==c .=", "==w p. .p =c.", "xx ==h ~. .=c", "=t ==s t= =c.", "~. .~ ~. .=c", "^. == xx =c=G =.", "==i g. ==b =c.", "==O xx .p =c.", "==w =.i .= x= =c."])
    ];

    // Gulp the serpent owns these stretches. Its phrases stay simple because the bites are the puzzle.
    static readonly string[] Lair = ["== =c= .= ==", "=. == .=c ==", ".= .= == =c=", "=c= =. =. =="];

    public static void Extend(RunState s)
    {
        var course = Courses.All[s.Map];
        int top = s.Floors.Count == 0 ? 0 : s.Floors[^1].Row + 1;
        while (top <= s.Highest + 13)
        {
            if (top == 0)
            {
                s.Floors.Add(new Floor { Left = Kind.Solid, Right = Kind.Solid });
                top++;
                Write(s, course.Opening, ref top, false);
                continue;
            }
            int z = course.ZoneAt(top), start = course.Zones[z].Start;
            var biome = Biomes[course.Zones[z].Area];
            if (top == start)
            {
                // A calm gate to take in the new area, with something useful just past it.
                Write(s, "=c=c == =P.", ref top, Next(s) < .5f);
                continue;
            }
            string phrase;
            if (course.InLair(top) || course.InLair(top + 2)) phrase = Pick(s, Lair);
            else if (course.Often > 0 && Next(s) < course.Often) phrase = Pick(s, course.Own);
            else
            {
                int next = z + 1 < course.Zones.Length ? course.Zones[z + 1].Start : start + 160;
                float hard = Math.Clamp((top - start - 10) / (float)(next - start) * .7f, 0, .6f) + (z > 2 ? .05f : 0);
                phrase = Pick(s, Next(s) < hard ? biome.Hard : biome.Easy);
            }
            Write(s, phrase, ref top, Next(s) < .5f);
        }
        while (s.Floors[0].Row < s.Highest - 8 && s.Floors[0].Row < s.Row - 2) s.Floors.RemoveAt(0);
    }

    static void Write(RunState s, string phrase, ref int top, bool mirror)
    {
        int from = top;
        int gate = int.MaxValue;
        foreach (var zone in Courses.All[s.Map].Zones) if (zone.Start > from) { gate = zone.Start; break; }
        foreach (var token in phrase.Split(' '))
        {
            // Never let a phrase spill past the gate of the next area.
            if (top == gate) return;
            var floor = new Floor { Row = top, Offset = Next(s) * 12 };
            int i = 0;
            (floor.Left, floor.LeftItem) = ReadLane(token, ref i);
            (floor.Right, floor.RightItem) = ReadLane(token, ref i);
            if (i < token.Length)
                (floor.Foe, floor.FoeSide) = token[i] switch
                {
                    'b' => (Foe.Bat, Lane.Both),
                    'h' => (Foe.Ghost, Lane.Both),
                    's' => (Foe.Spider, Lane.Both),
                    'w' => (Foe.Wheel, Lane.Both),
                    'o' => (Foe.Toad, Lane.Left),
                    'O' => (Foe.Toad, Lane.Right),
                    'i' => (Foe.Icicle, Lane.Left),
                    'I' => (Foe.Icicle, Lane.Right),
                    _ => throw new FormatException(token)
                };
            // An icicle hangs over a lane you could actually be standing in.
            if (floor.Foe == Foe.Icicle)
                floor.FoeSide = floor.Left == Kind.None ? Lane.Right : floor.Right == Kind.None ? Lane.Left : floor.FoeSide;
            // Nobody should be thrown at the start of an area they cannot see yet.
            if (gate - top <= 2)
            {
                if (floor.Left == Kind.Spring) floor.Left = Kind.Solid;
                if (floor.Right == Kind.Spring) floor.Right = Kind.Solid;
            }
            if (mirror)
            {
                (floor.Left, floor.Right) = (floor.Right, floor.Left);
                (floor.LeftItem, floor.RightItem) = (floor.RightItem, floor.LeftItem);
                if (floor.FoeSide is Lane.Left or Lane.Right) floor.FoeSide ^= Lane.Both;
            }
            Roll(s, ref floor.LeftItem);
            Roll(s, ref floor.RightItem);
            s.Floors.Add(floor);
            top++;
        }
    }

    static void Roll(RunState s, ref Item item)
    {
        // Carrots now and then become something better.
        if (item == Item.Carrot && s.Floors[^1].Row > 14)
        {
            float luck = Next(s);
            if (luck < .055f) item = Item.Random;
            else if (luck < .09f) item = Item.Gold;
        }
        if (item != Item.Random) return;
        float roll = Next(s);
        item = roll < .3f ? Item.Bubble : roll < .52f ? Item.Rocket : roll < .76f ? Item.Frost : Item.Magnet;
    }

    static (Kind, Item) ReadLane(string token, ref int i)
    {
        Kind kind = token[i++] switch
        {
            '.' => Kind.None, '=' => Kind.Solid, '~' => Kind.Brittle, '^' => Kind.Spring, 'x' => Kind.Spikes,
            'p' => Kind.Phase, 'g' => Kind.Glider, 't' => Kind.Thorn, 'c' => Kind.Solid, 'G' => Kind.Solid,
            _ => throw new FormatException(token)
        };
        Item item = token[i - 1] == 'c' ? Item.Carrot : token[i - 1] == 'G' ? Item.Gold : Item.None;
        if (item == Item.None && i < token.Length && token[i] is 'c' or 'G' or 'P')
            item = token[i++] switch { 'c' => Item.Carrot, 'G' => Item.Gold, _ => Item.Random };
        return (kind, item);
    }

    static string Pick(RunState s, string[] from)
    {
        // Avoid playing the same phrase twice in a row.
        int i = (int)(Next(s) * from.Length);
        if (from[i] == s.LastPhrase) i = (i + 1) % from.Length;
        return s.LastPhrase = from[i];
    }

    /// <summary>A small serializable generator so a saved or daily climb always continues the same way.</summary>
    public static float Next(RunState s)
    {
        uint x = s.Rng;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        s.Rng = x;
        return (x >> 8) / 16777216f;
    }

    public static void ParseAll()
    {
        // Fails loudly in the test run if a phrase has a typo.
        foreach (var phrase in Biomes.SelectMany(b => b.Easy.Concat(b.Hard)).Concat(Lair).Concat(Courses.All.SelectMany(c => c.Own.Append(c.Opening))))
        {
            var s = new RunState { Rng = 7 };
            s.Floors.Add(new Floor());
            int top = 1;
            Write(s, phrase, ref top, false);
        }
    }
}
