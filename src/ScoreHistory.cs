using System.Text.Json;

namespace PulseCheck;

public sealed record ScorePoint(DateTime When, int Score);

/// <summary>The score of the last analyses (manual or automatic), newest first, kept in a small local file.</summary>
public static class ScoreHistory
{
    public const int Keep = 30;

    public static string FilePath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseCheck", "scores.json");

    public static List<ScorePoint> Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<List<ScorePoint>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { /* a damaged history is simply empty */ }
        return new();
    }

    /// <summary>Adds a point, unless the previous one is less than a minute old (the same analysis counted twice).</summary>
    public static void Add(DateTime when, int score)
    {
        try
        {
            var list = Load();
            if (list.Count > 0 && Math.Abs((when - list[0].When).TotalSeconds) < 60) return;
            list.Insert(0, new ScorePoint(when, score));
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(list.Take(Keep).ToList()));
        }
        catch (Exception e) { CrashLog.Write(e, "score history"); }
    }
}
