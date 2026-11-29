using System.Windows;

namespace PulseCheck;

/// <summary>One button in the Diagnostic that applies every fix PulseCheck can make without asking the user to choose anything.</summary>
public partial class MainWindow
{
    /// <summary>Fixes that need no choice from the user (no list to tick) and do not restart the PC.</summary>
    internal static readonly string[] BatchFixes = { "power", "refresh", "proxy", "game_capture", "game_mode", "cleantemp" };

    List<string> BatchFixIds()
    {
        var ids = new List<string>();
        foreach (var r in results) if (Fixes.ForCheck(r) is string id) ids.Add(id);
        if (hw != null && !PremiumLocked) foreach (var s in Advisor.Sorted(Advisor.Build(hw, usage))) if (s.FixId != null && !PackageInfo.Blocks(s.FixId)) ids.Add(s.FixId);
        return ids.Where(i => BatchFixes.Contains(i) && !doneFix.Contains(i)).Distinct().ToList();
    }

    async void FixAllNow()
    {
        var fixes = BatchFixIds().Select(Fixes.Create).Where(f => f != null && f.Ready).Select(f => f!).ToList();
        if (fixes.Count == 0) return;

        var text = new System.Text.StringBuilder();
        foreach (var f in fixes)
        {
            text.AppendLine("• " + f.Title.Text);
            foreach (var p in f.Plan(hw)) text.AppendLine("    " + p.Text);
        }
        var ask = MessageBox.Show(this, Loc.T("fx.all_body", text.ToString().TrimEnd()), Loc.T("fx.all_title"), MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ask != MessageBoxResult.Yes) return;

        int ok = 0, bad = 0;
        foreach (var f in fixes)
        {
            f.CaptureSelection();
            FixOutcome o;
            try { o = await Task.Run(() => f.Apply(hw)); }
            catch (Exception e) { o = new FixOutcome(false, new Msg("fx.failed", e.Message)); }
            if (o.Ok) { ok++; FixLog.Write("APPLY", f.Id, f.Title.Text); applied.Add(new Applied(f, o)); doneFix.Add(f.Id); }
            else { bad++; FixLog.Write("FAILED", f.Id, o.Error?.Text ?? ""); }
        }
        Render();
        MessageBox.Show(this, Loc.T("fx.all_done", ok, bad), Loc.T("fx.all_title"), MessageBoxButton.OK, bad == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
}
