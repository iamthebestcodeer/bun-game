using System.Numerics;

enum Phase { Drop, Ready, Jump, Fall, Rocket, Splash, Over }
enum Bite { Away, Warn, Strike, Retreat }

/// <summary>The complete state of a climb. Saving, resuming and look-ahead all copy exactly this.</summary>
sealed class RunState
{
    public Phase Phase;
    public int Highest, Row, Ticks, Carrots, Flow, BestFlow, LastLand, Smashed, Springs, Close;
    public int FrostEnd, MagnetEnd, SurgeEnd, ImmuneEnd, TargetRow, SmashChain;
    public int Map; // Which of the courses this is.
    public string Day = ""; // The date of a daily climb, which can outlast midnight.
    public bool Shield, Daily, Singed;
    public bool Clutching, Clutched; // Reaching for a ledge mid-fall, and whether this fall's one try is spent.
    public Lane Drift; // Where a falling rabbit is steering.
    public int[] Perks = new int[4]; // Bubble, rocket, frost, magnet
    public Lane Side = Lane.Left, Queued;
    public Vector2 Feet, Origin, Target;
    public float Age, Duration, Speed, Camera, Lava;
    public uint Rng = 1;
    public string LastPhrase = "";
    public List<Floor> Floors = [];

    // Gulp
    public Bite Bite;
    public int BiteAt, BiteRow, Bites;
    public Lane BiteSide = Lane.Left;

    public RunState Clone()
    {
        var copy = (RunState)MemberwiseClone();
        copy.Floors = new(Floors.Count);
        foreach (var f in Floors) copy.Floors.Add(f.Clone());
        copy.Perks = [.. Perks];
        return copy;
    }

    public Floor? At(int row)
    {
        if (Floors.Count == 0) return null;
        int i = row - Floors[0].Row;
        return i >= 0 && i < Floors.Count ? Floors[i] : null;
    }

    /// <summary>Reject truncated or hand-edited saves instead of crashing halfway up the shaft.</summary>
    public bool Valid()
    {
        if (Phase is Phase.Splash or Phase.Over || Floors is not { Count: >= 8 and < 80 } || Row < 0 || Highest < Row
            || Side is not (Lane.Left or Lane.Right) || !float.IsFinite(Feet.X + Feet.Y + Camera + Lava + Speed + Age)
            || (Phase == Phase.Jump && Duration <= 0) || Rng == 0 || Perks is not { Length: 4 }
            || Map < 0 || Map >= Courses.All.Length || Day == null) return false;
        for (int i = 0; i < Floors.Count; i++)
            if (Floors[i] == null || Floors[i].Row != Floors[0].Row + i) return false;
        return At(Row) != null && Floors[^1].Row > Highest + 4;
    }
}
