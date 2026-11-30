using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace PulseCheck;

/// <summary>The part of the Speedtest tab that explains the result in plain words.</summary>
public partial class MainWindow
{
    static string LevelBrush(SpeedLevel l) => l switch { SpeedLevel.Great or SpeedLevel.Good => "Ok", SpeedLevel.Tight => "Warn", _ => "Bad" };
    static string LevelKey(SpeedLevel l) => l switch { SpeedLevel.Great => "sp.l_great", SpeedLevel.Good => "sp.l_good", SpeedLevel.Tight => "sp.l_tight", _ => "sp.l_bad" };

    void AddSpeedAnalysis(double down, double up, double ping, double jitter)
    {
        var v = SpeedAdvice.Evaluate(down, up, ping, jitter);
        string tone = LevelBrush(v.Level);

        // verdict: the mark, a sentence, and what it means for a film and a photo
        var verdict = new Grid { Margin = new Thickness(20, 16, 20, 16) };
        verdict.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        verdict.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var mark = new StackPanel { Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Center };
        var score = new TextBlock { FontSize = 38, FontWeight = FontWeights.Bold, Foreground = Theme.Br(tone), HorizontalAlignment = HorizontalAlignment.Center };
        score.Inlines.Add(new System.Windows.Documents.Run(v.Score.ToString(CultureInfo.CurrentUICulture)));
        score.Inlines.Add(new System.Windows.Documents.Run("/10") { FontSize = 16, Foreground = Theme.Br("Muted"), FontWeight = FontWeights.Normal });
        mark.Children.Add(score);
        mark.Children.Add(Text(Loc.T("sp.score"), 11.5, null, "Muted"));
        ((TextBlock)mark.Children[1]).HorizontalAlignment = HorizontalAlignment.Center;
        verdict.Children.Add(mark);

        string titleKey = v.Level switch { SpeedLevel.Great => "sp.v_great", SpeedLevel.Good => "sp.v_good", SpeedLevel.Tight => "sp.v_tight", _ => "sp.v_bad" };
        var weak = v.Rows.Where(r => r.Level >= SpeedLevel.Tight).Select(r => Loc.T(r.NameKey)).ToList();
        string detail = weak.Count == 0 ? Loc.T("sp.v_d_great") : Loc.T(v.Level == SpeedLevel.Bad ? "sp.v_d_bad" : "sp.v_d_weak", string.Join(", ", weak));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Text(Loc.T(titleKey), 16.5, FontWeights.SemiBold));
        words.Children.Add(Text(detail, 13, null, "Muted", new Thickness(0, 3, 0, 8)));
        words.Children.Add(Text("▼  " + Loc.T("sp.eg_down", SpeedAdvice.Duration(SpeedAdvice.Seconds(down, 2048))), 12.5, null, "Muted"));
        words.Children.Add(Text("▲  " + Loc.T("sp.eg_up", SpeedAdvice.Duration(SpeedAdvice.Seconds(up, 5))), 12.5, null, "Muted", new Thickness(0, 2, 0, 0)));
        Grid.SetColumn(words, 1); verdict.Children.Add(words);
        var vcard = Card(verdict); vcard.BorderBrush = Theme.Br(tone); ResultsPanel.Children.Add(vcard);

        // each use: what it asks for, what you have, and how much room there is
        ResultsPanel.Children.Add(Text(Loc.T("sp.uses"), 15, FontWeights.SemiBold, "Ink", new Thickness(2, 14, 0, 2)));
        ResultsPanel.Children.Add(Text(Loc.T("sp.mark_hint"), 12, null, "Muted", new Thickness(2, 0, 0, 8)));
        var list = new StackPanel();
        for (int i = 0; i < v.Rows.Count; i++)
        {
            var r = v.Rows[i];
            string rowTone = LevelBrush(r.Level);
            var row = new Grid { Margin = new Thickness(16, 12, 16, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel();
            left.Children.Add(Text(Loc.T(r.NameKey), 14, FontWeights.SemiBold));
            left.Children.Add(Track(r.Ratio, rowTone));
            string line = r.IsLatency
                ? Loc.T("sp.need_ping", r.Need.ToString("0"), r.Have.ToString("0"))
                : Loc.T("sp.need_mbps", r.Need.ToString("0"), r.Have.ToString("0"));
            if (r.Ratio >= 2) line += " · " + Loc.T("sp.times", Math.Floor(r.Ratio).ToString("0"));
            left.Children.Add(Text(line, 12.5, null, "Muted"));
            ((TextBlock)left.Children[2]).TextWrapping = TextWrapping.Wrap;
            row.Children.Add(left);
            var pill = new Border
            {
                Background = Theme.Br("Soft"), BorderBrush = Theme.Br(rowTone), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(14, 0, 0, 0), Child = Text(Loc.T(LevelKey(r.Level)), 12, FontWeights.SemiBold, rowTone),
            };
            Grid.SetColumn(pill, 1); row.Children.Add(pill);
            list.Children.Add(row);
            if (i < v.Rows.Count - 1) list.Children.Add(new Border { Height = 1, Background = Theme.Br("Line") });
        }
        ResultsPanel.Children.Add(Card(list));

        if (v.TipKey is string tip)
        {
            var t = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
            t.Children.Add(Text("💡  " + Loc.T("sp.tip_title"), 13.5, FontWeights.SemiBold, "Warn"));
            t.Children.Add(Text(Loc.T(tip), 13, null, "Ink", new Thickness(0, 3, 0, 0)));
            ((TextBlock)t.Children[1]).TextWrapping = TextWrapping.Wrap;
            var tc = Card(t); tc.BorderBrush = Theme.Br("Warn"); tc.Margin = new Thickness(0, 12, 0, 0);
            ResultsPanel.Children.Add(tc);
        }
        ResultsPanel.Children.Add(Text(Loc.T("sp.thresholds"), 11.5, null, "Muted", new Thickness(2, 8, 0, 4)));
    }

    /// <summary>A bar: filled up to what you have (full at four times the minimum), with a white mark at the minimum.</summary>
    static UIElement Track(double ratio, string tone)
    {
        double frac = Math.Clamp(ratio / 4, 0.03, 1);
        var g = new Grid { Height = 8, Margin = new Thickness(0, 7, 0, 6) };
        g.Children.Add(new Border { Background = Theme.Br("Line"), CornerRadius = new CornerRadius(4) });
        var fill = new Grid();
        fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frac, GridUnitType.Star) });
        fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - frac + 0.0001, GridUnitType.Star) });
        fill.Children.Add(new Border { Background = Theme.Br(tone), CornerRadius = new CornerRadius(4) });
        g.Children.Add(fill);
        var need = new Grid();
        need.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.25, GridUnitType.Star) });
        need.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.75, GridUnitType.Star) });
        need.Children.Add(new Border { Width = 2, Height = 16, Background = Theme.Br("Ink"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center });
        g.Children.Add(need);
        return g;
    }

    void AddSpeedHistory()
    {
        var history = SpeedHistory.Load();
        if (history.Count == 0) return;
        var last = history.Take(5).Reverse().ToList();           // oldest on the left, newest on the right
        double max = Math.Max(1, last.Max(h => h.DownMbps));

        var sp = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        string hint = last.Count >= 3 && Math.Abs(last[^1].DownMbps - last.Max(h => h.DownMbps)) < 0.01
            ? Loc.T("sp.hist_best", last.Count) : Loc.T("sp.hist_n", last.Count);
        sp.Children.Add(Text(Loc.T("sp.history"), 14, FontWeights.SemiBold));
        sp.Children.Add(Text(hint, 12.5, null, "Muted", new Thickness(0, 2, 0, 8)));
        var bars = new Grid { Height = 56 };
        for (int i = 0; i < last.Count; i++)
        {
            bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var b = new Border
            {
                Background = Theme.Br(i == last.Count - 1 ? "Ok" : "Accent"), CornerRadius = new CornerRadius(3, 3, 0, 0), Margin = new Thickness(3, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Bottom, Height = Math.Max(4, 56 * last[i].DownMbps / max),
                ToolTip = $"{last[i].When:g} · ▼ {last[i].DownMbps:0.0} Mb/s · ▲ {last[i].UpMbps:0.0} Mb/s · {last[i].PingMs:0} ms",
            };
            Grid.SetColumn(b, i); bars.Children.Add(b);
        }
        sp.Children.Add(bars);
        sp.Children.Add(Text(string.Join("  ·  ", last.Select(h => h.DownMbps.ToString("0"))) + " Mb/s", 12, null, "Muted", new Thickness(0, 6, 0, 0)));
        ResultsPanel.Children.Add(Card(sp));
    }
}
