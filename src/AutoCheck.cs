using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PulseCheck;

/// <summary>
/// The automatic check: PulseCheck scans the PC without opening a window (started by a Windows scheduled task),
/// saves an HTML report and shows a notification with the score. Read-only, nothing is sent anywhere.
/// </summary>
public static class AutoCheck
{
    public const string Flag = "--auto-check";
    public const string DailyFlag = "--daily";
    public const int KeepReports = 20;
    public static TimeSpan MinGap { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Reports go to the user's Documents folder (visible, and not virtualized inside the Store package).</summary>
    public static string Dir { get; set; } = Environment.GetEnvironmentVariable("PULSECHECK_REPORTS")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PulseCheck", "Rapports");

    static readonly Regex NameRe = new(@"^auto-(\d{8})-(\d{6})-(\d{1,3})\.html$", RegexOptions.Compiled);

    public sealed record Entry(string Path, DateTime When, int Score);

    static IEnumerable<Entry> Entries()
    {
        if (!Directory.Exists(Dir)) yield break;
        foreach (var f in Directory.EnumerateFiles(Dir, "auto-*.html"))
        {
            var m = NameRe.Match(System.IO.Path.GetFileName(f));
            if (!m.Success) continue;
            if (!DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)) continue;
            yield return new Entry(f, when, int.Parse(m.Groups[3].Value));
        }
    }

    /// <summary>The most recent automatic report, or null.</summary>
    public static Entry? Last() => Entries().OrderByDescending(e => e.When).FirstOrDefault();

    /// <summary>The latest reports, newest first.</summary>
    public static IReadOnlyList<Entry> Recent(int count) => Entries().OrderByDescending(e => e.When).Take(count).ToList();

    /// <summary>True when no automatic check was made during the last <see cref="MinGap"/>.</summary>
    public static bool IsDue(DateTime now) => Last() is not { } l || now - l.When >= MinGap;

    public static void Prune(int keep = KeepReports)
    {
        foreach (var e in Entries().OrderByDescending(e => e.When).Skip(keep))
            try { File.Delete(e.Path); } catch { /* a locked old report is not worth an error */ }
    }

    /// <summary>Runs one check. Returns the report, or null when skipped (daily mode and already checked today).</summary>
    public static async Task<Entry?> RunAsync(bool daily, bool notify)
    {
        if (daily && !IsDue(DateTime.Now)) return null;
        Loc.Set(Loc.Detect());
        var scanner = new Scanner { Speed = false };      // no download in the background
        var results = Scanner.ApplyIgnores(await scanner.RunAsync(new Progress<(int i, int n, string label)>()), AppSettings.Current.IgnoredChecks);
        var hw = scanner.Hardware;
        var usage = HardwareProbe.GuessUsage(hw);
        int score = Scanner.Score(results);
        int fail = results.Count(r => r.Status == Status.Fail), warn = results.Count(r => r.Status == Status.Warn);

        Directory.CreateDirectory(Dir);
        var now = DateTime.Now;
        var path = System.IO.Path.Combine(Dir, $"auto-{now:yyyyMMdd-HHmmss}-{score}.html");
        File.WriteAllText(path, Report.Build(results, hw, usage), new UTF8Encoding(true));
        Prune();
        var entry = new Entry(path, now, score);
        ScoreHistory.Add(now, score);

        if (notify)
        {
            int level = fail > 0 || score < 80 ? 3 : warn > 0 ? 2 : 1;
            string text = fail + warn == 0 ? Loc.T("ac.notif_ok") : Loc.T("ac.notif_bad", fail, warn);
            await Notifier.ShowAsync(Loc.T("ac.notif_title", score), text, level, () => Open(path), 12000);
        }
        return entry;
    }

    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) { CrashLog.Write(e, "open report"); }
    }
}
