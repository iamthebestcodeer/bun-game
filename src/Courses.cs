/// <summary>A stretch of one area. The area picks the art, ledges and phrases.</summary>
readonly record struct Zone(int Area, int Start);

/// <summary>The one thing about playing that is different on a map.</summary>
enum Rule
{
    None,
    Floaty,   // Falls are slow, with time to pick a clutch.
    Dark,     // Only the rabbit and glowing things light the way.
    Ice,      // Ledges slide you towards the gap.
    Waves,    // The lava surges and rests in turn.
    Snakes,   // Dodging a bite pays.
    Downhill, // Hardest at the bottom.
    Cool      // Carrots push the lava back.
}

/// <summary>
/// A map: which areas come when, how it opens, and the twist that runs through it.
/// Every map ends in the open sky at the same height, so floors mean the same thing everywhere.
/// </summary>
sealed record Course(string Name, string Twist, string Opening, Zone[] Zones, (int From, int To)[] Lairs, int[] Surges)
{
    /// <summary>Phrases only this map has, and how often they turn up.</summary>
    public string[] Own = [];
    public Rule Rule;
    public float Often, Lava = 1, Life = 1;

    public int ZoneAt(int row)
    {
        for (int i = Zones.Length - 1; i > 0; i--) if (row >= Zones[i].Start) return i;
        return 0;
    }
    public int AreaAt(int row) => Zones[ZoneAt(row)].Area;
    public string NameAt(int row) => Tower.Biomes[AreaAt(row)].Name;

    /// <summary>The songs go from calm to intense in this order, whatever the areas are.</summary>
    public int MoodAt(int row) => ZoneAt(row) is var i && i == Zones.Length - 1 ? 5 : Math.Min(i, 4);

    // Past the surface every map carries on the same way, for good.
    public bool InLair(int row)
    {
        foreach (var (from, to) in Lairs) if (row >= from && row <= to) return true;
        return row > Tower.Surface && row % 100 is >= 70 and <= 84;
    }
    /// <summary>Which floor's speed to play at.</summary>
    public int Pace(int row) => Rule == Rule.Downhill && row < Tower.Surface ? 45 - row * 35 / Tower.Surface : row;
    public bool SurgeAt(int row) => Array.IndexOf(Surges, row) >= 0 || (row > Tower.Surface && row % 100 == 40);
}

/// <summary>The main climb, then the seven maps the daily climb goes through, one for each day of the week.</summary>
static class Courses
{
    public static readonly Course[] All =
    [
        new("The Shaft", "The way out",
            "=. =. .= .= =c. .=c =. =. .=c =c= .= ==b =. =c. .= .= ==b .=c =. =.",
            [new(0, 0), new(1, 40), new(2, 90), new(3, 150), new(4, 220), new(5, Tower.Surface)],
            [(76, 88), (204, 217), (284, 298)], [60, 125, 180, 250]),

        new("Mushroom Madness", "Mushrooms everywhere, and slow floaty falls",
            "== =. ^. == ==c =c= .= =c. .^ == == =c= =.",
            [new(2, 0), new(0, 60), new(2, 110), new(1, 200), new(5, Tower.Surface)],
            [(180, 193), (284, 298)], [90, 160, 240])
        {
            Rule = Rule.Floaty,
            Own = ["^. == ==c =c=", ".^ == ==c GG =c.", "=. ^. == ==c =c= .=", "^. == == ^= == ==c =c=", "=c. .^ == =cc =c= =."], Often = .5f
        },
        new("Ghost Shift", "Lights out! You only see what's near you",
            "== =. .= =c. pp .= =c= =. .p =c= ==h =. .=c",
            [new(1, 0), new(0, 60), new(1, 110), new(3, 200), new(5, Tower.Surface)],
            [(80, 92), (284, 298)], [140, 230])
        {
            Rule = Rule.Dark,
            Own = ["pp .= =c.", "==h .= .=c ==h =.", "=. p. =c= .p =c.", "==h =. p= .=c", "=c. pp ==h =c."], Often = .45f
        },
        new("Cold Snap", "Slippery ice slides you towards the gap",
            "== =. .= =c= g. =c= .= ~= =c. =. =.i .=c",
            [new(3, 0), new(1, 70), new(3, 120), new(2, 220), new(5, Tower.Surface)],
            [(96, 108), (284, 298)], [60, 170, 250])
        {
            Rule = Rule.Ice,
            Own = ["g. =c= .=", "~. .~ =c. .=", "=.i .= ==I =c.", "=. ~~ .=c =.", "g= .= =c= =."], Often = .4f, Lava = .95f
        },
        new("Frying Pan", "The lava comes in waves. Climb while it rests",
            "== =. .= =c. x= .= =c= ==w =. .=c =x =.",
            [new(4, 0), new(0, 60), new(4, 110), new(2, 200), new(5, Tower.Surface)],
            [(84, 96), (284, 298)], [40, 140, 240])
        {
            Rule = Rule.Waves,
            Own = ["==w =. .=c", "x= .= =c. =.", "=. xx =c= .=", "=x =. ==w .=c", "=. x= =x =c="], Often = .4f, Lava = 1.08f, Life = 1.15f
        },
        new("Snake Pit", "Gulp never quits. Dodge his bites for carrots",
            "== =. .= =c. .=c =. =c= .= .= =c.",
            [new(0, 0), new(2, 60), new(1, 120), new(4, 200), new(5, Tower.Surface)],
            [(20, 30), (44, 55), (72, 84), (100, 112), (134, 146), (164, 176), (210, 222), (242, 254), (284, 298)], [92, 190])
        {
            Rule = Rule.Snakes,
            Own = ["== =c= .= ==", "=c. .= =c= =.", "=c= =. .=c =="], Often = .35f, Life = 1.1f, Lava = .95f
        },
        new("Wrong Way Up", "Hard at the bottom, easier as you climb",
            "== =. .= =c. .=c =. ==w =c= .= =c.",
            [new(4, 0), new(3, 50), new(2, 110), new(1, 180), new(0, 240), new(5, Tower.Surface)],
            [(90, 102), (220, 233), (284, 298)], [70, 150, 260]) { Rule = Rule.Downhill },

        new("Carrot Rush", "Every carrot you grab pushes the lava back",
            "== =cc =c. .=c cc =c= =. .=c =G= .= cc =c.",
            [new(0, 0), new(3, 60), new(2, 130), new(4, 210), new(5, Tower.Surface)],
            [(108, 120), (284, 298)], [30, 80, 145, 190, 235, 270])
        {
            Rule = Rule.Cool,
            Own = ["=c. cc .=c =c=", "cc =c. =c= .=c", ".=c cc GG =c.", "=cc .=c =c. cc", "=c. =cc ==b =c="], Often = .5f, Life = 1.1f
        }
    ];

    // Sunday first, to match DayOfWeek.
    static readonly int[] Week = [7, 1, 2, 3, 4, 5, 6];

    /// <summary>The map everyone plays on a given day.</summary>
    public static int On(DateTime day) => Week[(int)day.DayOfWeek];

    /// <summary>The layout changes every day too, so next week's visit to a map is a new climb.</summary>
    public static uint Seed(DateTime day) => (uint)(day.Year * 10000 + day.Month * 100 + day.Day) * 2654435761;
}
