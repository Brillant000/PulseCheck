namespace PulseCheck;

public enum SpeedLevel { Great, Good, Tight, Bad }

/// <summary>One everyday use and how the measured connection compares with the minimum it asks for.</summary>
public sealed record UsageRow(string NameKey, bool IsLatency, double Need, double Have, double Ratio, SpeedLevel Level);

public sealed record SpeedVerdict(int Score, SpeedLevel Level, IReadOnlyList<UsageRow> Rows, string? TipKey);

/// <summary>
/// Turns the four measures of a speed test into plain words: a mark out of 10, a verdict, and for each use how much room there is.
/// The minimums are common rules of thumb (a guide, not a guarantee).
/// </summary>
public static class SpeedAdvice
{
    public const double WebMbps = 5, Video4kMbps = 25, CallUpMbps = 5, GamePingMs = 60, GameJitterMs = 30;

    public static SpeedLevel LevelOf(double ratio) => ratio >= 3 ? SpeedLevel.Great : ratio >= 1.5 ? SpeedLevel.Good : ratio >= 1 ? SpeedLevel.Tight : SpeedLevel.Bad;

    public static SpeedVerdict Evaluate(double downMbps, double upMbps, double pingMs, double jitterMs)
    {
        double gameRatio = Math.Min(GamePingMs / Math.Max(pingMs, 1), GameJitterMs / Math.Max(jitterMs, 1));
        var rows = new List<UsageRow>
        {
            Row("sp.u_web", false, WebMbps, downMbps, downMbps / WebMbps),
            Row("sp.u_4k", false, Video4kMbps, downMbps, downMbps / Video4kMbps),
            Row("sp.u_game", true, GamePingMs, pingMs, gameRatio),
            Row("sp.u_call", false, CallUpMbps, upMbps, upMbps / CallUpMbps),
        };
        var worst = rows.Max(r => r.Level);
        // one use only a little under its minimum (for example a jitter of 43 ms against a limit of 30) is "a point to watch", not "insufficient"
        if (worst == SpeedLevel.Bad && rows.Min(r => r.Ratio) >= 0.5) worst = SpeedLevel.Tight;
        int score = (int)Math.Round(10 * rows.Average(r => Math.Min(1.0, r.Ratio / 3)));
        string? tip = null;
        if (rows[2].Level >= SpeedLevel.Tight) tip = "sp.tip_wifi";
        else if (rows[0].Level >= SpeedLevel.Tight || rows[1].Level >= SpeedLevel.Tight) tip = "sp.tip_slow";
        else if (rows[3].Level >= SpeedLevel.Tight) tip = "sp.tip_calls";
        return new SpeedVerdict(Math.Clamp(score, 0, 10), worst, rows, tip);
    }

    static UsageRow Row(string key, bool latency, double need, double have, double ratio) => new(key, latency, need, have, ratio, LevelOf(ratio));

    /// <summary>Seconds to move <paramref name="megabytes"/> at <paramref name="mbps"/>.</summary>
    public static double Seconds(double mbps, double megabytes) => mbps <= 0 ? double.PositiveInfinity : megabytes * 8 / mbps;

    /// <summary>"&lt; 1 s", "12 s", "3 min", "1 h 05": the same in every language.</summary>
    public static string Duration(double seconds)
    {
        if (double.IsInfinity(seconds) || double.IsNaN(seconds)) return "–";
        if (seconds < 1) return "< 1 s";
        if (seconds < 60) return $"{Math.Round(seconds):0} s";
        if (seconds < 3600) return $"{Math.Max(1, Math.Round(seconds / 60)):0} min";
        int h = (int)(seconds / 3600), m = (int)Math.Round((seconds - h * 3600) / 60);
        if (m == 60) { h++; m = 0; }
        return $"{h} h {m:00}";
    }
}
