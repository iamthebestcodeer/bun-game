using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>Everything that outlives a run.</summary>
sealed class Profile
{
    public int Best, Carrots, Skin, Song, Music = 8, Sounds = 8, Shake = 2, Detail = 2;
    public bool Muted, Fullscreen, Effects = true, Surfaced;
    public List<int> Skins = [0];
    public int[] Perks = new int[4];
    public List<string> Feats = [];
    public int Runs, Floors, Gathered, Smashed, Springs, BestFlow, Serpents, CloseCalls;
    public int DailyBest;
    public string DailyDay = "";
    public int[] MapBest = new int[Courses.All.Length];
    public ulong Seen;
    public RunState? Run;

#if !BROWSER
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BunRun");
    static string FileOf(string name) => Path.Combine(Folder, name);
#endif

    static string Read(string version)
    {
#if BROWSER
        return Browser.Read("bunrun.save." + version);
#else
        string file = FileOf($"save-{version}.json");
        return File.Exists(file) ? File.ReadAllText(file) : "";
#endif
    }

    public static Profile Load()
    {
        try
        {
            string json = Read("v2");
            if (json.Length > 0) return Parse(json);
            // Earlier releases scored two points a floor. Their file stays where it is.
            json = Read("v1");
            if (json.Length > 0) return Import(json);
#if !BROWSER
            if (File.Exists(FileOf("settings")) && int.TryParse(File.ReadLines(FileOf("settings")).FirstOrDefault(), out int points))
                return new Profile { Best = Math.Max(0, points / 2) };
#endif
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine(e.Message);
        }
        return new Profile();
    }

    public static Profile Import(string json)
    {
        using var old = JsonDocument.Parse(json);
        int Number(string name) => old.RootElement.TryGetProperty(name, out var v) && v.TryGetInt32(out int n) ? n : 0;
        var profile = new Profile
        {
            Best = Math.Max(0, Number("Best") / 2),
            Song = Number("Song"),
            Muted = old.RootElement.TryGetProperty("Muted", out var muted) && muted.ValueKind == JsonValueKind.True
        };
        return profile.Repair();
    }

    public static Profile Parse(string json) => (JsonSerializer.Deserialize(json, SaveJson.Default.Profile) ?? new()).Repair();

    /// <summary>A damaged value resets on its own instead of taking the whole save with it.</summary>
    Profile Repair()
    {
        Skins ??= [];
        if (!Skins.Contains(0)) Skins.Add(0);
        Skins.RemoveAll(s => s < 0 || s >= Burrow.Skins.Length);
        if (!Skins.Contains(Skin)) Skin = 0;
        Perks = Perks is { Length: 4 } ? [.. Perks.Select(p => Math.Clamp(p, 0, 3))] : new int[4];
        Feats ??= [];
        DailyDay ??= "";
        MapBest ??= [];
        Array.Resize(ref MapBest, Courses.All.Length);
        (Best, Carrots) = (Math.Max(0, Best), Math.Max(0, Carrots));
        (Music, Sounds, Shake) = (Math.Clamp(Music, 0, 10), Math.Clamp(Sounds, 0, 10), Math.Clamp(Shake, 0, 2));
        // Earlier saves only had lighting on or off.
        Detail = Effects ? Math.Clamp(Detail, 0, 2) : 0;
        Effects = true;
        if (Run != null && !Run.Valid()) Run = null;
        return this;
    }

    public string ToJson() => JsonSerializer.Serialize(this, SaveJson.Default.Profile);

    public void Save()
    {
#if BROWSER
        Browser.Write("bunrun.save.v2", ToJson());
#else
        try
        {
            Directory.CreateDirectory(Folder);
            string temp = FileOf($"save-v2.{Environment.ProcessId}.tmp");
            File.WriteAllText(temp, ToJson());
            File.Move(temp, FileOf("save-v2.json"), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine(e.Message); }
#endif
    }
}

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(Profile))]
partial class SaveJson : JsonSerializerContext;

/// <summary>What carrots buy.</summary>
static class Burrow
{
    public static readonly (string Name, int Price, string Line)[] Skins =
    [
        ("Bun", 0, "The original."),
        ("Snowdrop", 80, "Brought a scarf. To a volcano."),
        ("Berry", 150, "Mostly strawberry."),
        ("Sprout", 250, "Waters himself."),
        ("Midnight", 400, "Glows when nervous."),
        ("Bandit", 600, "Has never paid for a carrot."),
        ("Unit B-4", 900, "Hops are calculated."),
        ("Goldie", -1, "Reach the surface to earn the crown.")
    ];
    public static readonly (string Name, Item Item, string[] Levels)[] Perks =
    [
        ("Bubble", Item.Bubble, ["Blocks one hit. Upgrade to start with one", "", "", "Every climb starts in a bubble"]),
        ("Rocket", Item.Rocket, ["Blasts up 8 floors. Next: 10", "Blasts up 10 floors. Next: 12", "Blasts up 12 floors. Next: 14", "Blasts up 14 floors"]),
        ("Freeze", Item.Frost, ["Stops lava for 4 seconds. Next: 5", "Stops lava for 5 seconds. Next: 6", "Stops lava for 6 seconds. Next: 7", "Stops lava for 7 seconds"]),
        ("Magnet", Item.Magnet, ["Pulls carrots for 8 seconds. Next: 10", "Pulls carrots for 10 seconds. Next: 12", "Pulls carrots for 12 seconds. Next: 14", "Pulls carrots for 14 seconds"])
    ];
    static readonly int[] Prices = [60, 160, 350];

    /// <summary>The bubble has a single, dearer upgrade. The others have three.</summary>
    public static int Price(int perk, int level) => level >= 3 ? 0 : perk == 0 ? 500 : Prices[level];
    public static bool Buy(Profile p, int perk)
    {
        int price = Price(perk, p.Perks[perk]);
        if (p.Perks[perk] >= 3 || p.Carrots < price) return false;
        p.Carrots -= price;
        p.Perks[perk] = perk == 0 ? 3 : p.Perks[perk] + 1;
        return true;
    }
}

sealed record Feat(string Id, string Name, string Task, int Reward, int Goal, Func<Profile, RunState?, int> Progress);

static class Feats
{
    // Areas sit on other floors on the daily maps, so only the main climb counts towards reaching them.
    static int Shaft(Profile p, RunState? r) => Math.Max(p.Best, r is { Map: 0 } ? r.Highest : 0);

    public static readonly Feat[] All =
    [
        new("floor25", "Getting the hop of it", "Reach floor 25", 20, 25, (p, r) => Math.Max(p.Best, r?.Highest ?? 0)),
        new("ghost", "Lights out", "Reach the Ghostlight Caverns", 30, 40, (p, r) => Shaft(p, r)),
        new("glowcap", "Fun guy", "Reach the Glowcap Grotto", 50, 90, (p, r) => Shaft(p, r)),
        new("frost", "Cold feet", "Reach the Frostfang Pass", 80, 150, (p, r) => Shaft(p, r)),
        new("forge", "Out of the frying pan", "Reach the Ember Forge", 120, 220, (p, r) => Shaft(p, r)),
        new("surface", "Daylight", "Reach the surface", 300, 300, (p, r) => Math.Max(p.Surfaced ? 300 : 0, r?.Highest ?? 0)),
        new("flow25", "In the zone", "Chain 25 floors of flow", 40, 25, (p, r) => Math.Max(p.BestFlow, r?.BestFlow ?? 0)),
        new("flow60", "Untouchable", "Chain 60 floors of flow", 120, 60, (p, r) => Math.Max(p.BestFlow, r?.BestFlow ?? 0)),
        new("carrots50", "Snack run", "Collect 50 carrots in one climb", 40, 50, (_, r) => r?.Carrots ?? 0),
        new("carrots1000", "Hoarder", "Collect 1000 carrots in all", 150, 1000, (p, r) => p.Gathered + (r?.Carrots ?? 0)),
        new("smash10", "Bun of steel", "Smash 10 monsters", 60, 10, (p, r) => p.Smashed + (r?.Smashed ?? 0)),
        new("spring20", "Boing", "Bounce on 20 mushrooms", 40, 20, (p, r) => p.Springs + (r?.Springs ?? 0)),
        new("close5", "Medium rare", "Escape the lava's touch 5 times", 50, 5, (p, r) => p.CloseCalls + (r?.Close ?? 0)),
        new("serpent", "Hard to swallow", "Slip past Gulp", 80, 1, (p, _) => p.Serpents),
        new("runs25", "One more go", "Finish 25 climbs", 60, 25, (p, _) => p.Runs)
    ];

    /// <summary>Award anything newly finished. Rewards are paid once.</summary>
    public static Feat[] Check(Profile p, RunState? run)
    {
        List<Feat>? done = null;
        foreach (var feat in All)
        {
            if (p.Feats.Contains(feat.Id) || feat.Progress(p, run) < feat.Goal) continue;
            p.Feats.Add(feat.Id);
            p.Carrots += feat.Reward;
            (done ??= []).Add(feat);
        }
        return done == null ? [] : [.. done];
    }
}
