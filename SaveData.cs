using System.Text.Json;
using System.Text.Json.Serialization;
using System.Numerics;

sealed record SaveData(int Best, bool Muted, int Song, RunState? Run)
{
#if !BROWSER
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BunRun");
    static readonly string FileName = Path.Combine(Folder, "save-v1.json");
#endif

    public static SaveData Load()
    {
        try
        {
#if BROWSER
            string json = Browser.Read();
#else
            if (!File.Exists(FileName))
            {
                // Import scores and preferences from builds before v1.
                string old = Path.Combine(Folder, "settings");
                if (!File.Exists(old)) return new(0, false, 0, null);
                var lines = File.ReadAllLines(old);
                int.TryParse(lines.ElementAtOrDefault(0), out int best);
                bool.TryParse(lines.ElementAtOrDefault(1), out bool muted);
                int.TryParse(lines.ElementAtOrDefault(2), out int song);
                return new(best, muted, lines.ElementAtOrDefault(3) == "auto-v1" ? song : 0, null);
            }
            string json = File.ReadAllText(FileName);
#endif
            if (json.Length > 0 && JsonSerializer.Deserialize(json, SaveJson.Default.SaveData) is { } data)
                return data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine(e.Message);
        }
        return new(0, false, 0, null);
    }

    public void Write()
    {
        string json = JsonSerializer.Serialize(this, SaveJson.Default.SaveData);
#if BROWSER
        Browser.Write(json);
#else
        try
        {
            Directory.CreateDirectory(Folder);
            string temp = FileName + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, FileName, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine(e.Message); }
#endif
    }
}

sealed record LedgeTimer(int Row, Lane Side, int End);
sealed record RunState(Phase State, int Highest, int Row, Lane Side, Vector2 Feet, Vector2 Origin,
    Vector2 Target, float Duration, float Speed, float Time, float Age, float Camera, float Lava,
    float Immunity, int Ticks, Dictionary<int, Lane> Floors, Dictionary<int, float> Enemies, LedgeTimer[] Timers);

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(SaveData))]
partial class SaveJson : JsonSerializerContext;

sealed partial class Climb
{
    public bool InRun => State is Phase.Ready or Phase.Jump or Phase.Fall;

    public RunState? Snapshot() => !InRun ? null : new(State, Highest, Row, Side, Feet, Origin, target,
        duration, speed, Time, Age, Camera, Lava, Immunity, ticks, new(Floors), new(Enemies),
        touched.Select(k => new LedgeTimer(k.Row, k.Side, expiry[k])).ToArray());

    public bool Restore(RunState? run)
    {
        if (run is not { State: Phase.Ready or Phase.Jump or Phase.Fall, Side: Lane.Left or Lane.Right,
                Floors.Count: > 0 and <= 25, Enemies.Count: <= 25, Timers.Length: <= 25 }
            || run.Row < 0 || run.Highest < run.Row || !run.Floors.ContainsKey(run.Row + 1)
            || (run.State == Phase.Jump && run.Duration <= 0)
            || run.Timers.Any(t => t == null || !run.Floors.ContainsKey(t.Row))) return false;
        Start();
        State = run.State;
        Highest = run.Highest;
        Row = run.Row;
        Side = run.Side;
        Feet = run.Feet;
        Origin = run.Origin;
        target = run.Target;
        duration = run.Duration;
        speed = run.Speed;
        Time = run.Time;
        Age = run.Age;
        Camera = run.Camera;
        Lava = run.Lava;
        Immunity = run.Immunity;
        ticks = run.Ticks;
        Floors.Clear();
        Enemies.Clear();
        foreach (var entry in run.Floors) Floors.Add(entry.Key, entry.Value);
        foreach (var entry in run.Enemies) Enemies.Add(entry.Key, entry.Value);
        foreach (var t in run.Timers)
            if (expiry.TryAdd((t.Row, t.Side), t.End)) touched.Add((t.Row, t.Side));
        return true;
    }
}
