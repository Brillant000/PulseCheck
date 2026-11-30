using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PulseCheck;

/// <summary>The top of the Diagnostic tab: big score ring, verdict, and one tile per area.</summary>
public partial class MainWindow
{
    static readonly (string title, string[] cats)[] Tiles =
    {
        ("ui.tile_system", new[] { "cat.system", "cat.storage" }),
        ("ui.tile_security", new[] { "cat.security" }),
        ("ui.tile_network", new[] { "cat.network" }),
        ("ui.tile_newpc", new[] { "cat.newpc" }),
    };

    Border Hero()
    {
        bool scanned = results.Count > 0;
        int score = scanned ? Scanner.Score(results) : 0;
        int fail = results.Count(r => r.Status == Status.Fail), warn = results.Count(r => r.Status == Status.Warn);

        var ring = new ScoreRing { Width = 164, Height = 164, HorizontalAlignment = HorizontalAlignment.Center };
        ring.SetScore(scanned ? score : null);

        var col = new StackPanel { Margin = new Thickness(22, 18, 22, 16) };
        col.Children.Add(ring);

        if (!scanned)
        {
            var t1 = Text(Loc.T("ui.welcome_title"), 20, FontWeights.SemiBold, "Ink", new Thickness(0, 12, 0, 0)); t1.TextAlignment = TextAlignment.Center;
            var t2 = Text(Loc.T("ui.welcome"), 13.5, null, "Muted", new Thickness(8, 8, 8, 0)); t2.TextAlignment = TextAlignment.Center;
            col.Children.Add(t1); col.Children.Add(t2);
            col.Children.Add(ActionRow(scanned: false, secondaryScan: false));
        }
        else
        {
            string verdict = score >= 90 ? "ui.v_excellent" : score >= 75 ? "ui.v_good" : score >= 60 ? "ui.v_watch" : "ui.v_bad";
            var v = Text(Loc.T(verdict), 20, FontWeights.SemiBold, "Ink", new Thickness(0, 10, 0, 0)); v.TextAlignment = TextAlignment.Center;
            var s = Text(fail + warn == 0 ? Loc.T("ui.v_none") : Loc.T("ui.v_n", fail, warn), 13.5, null, "Muted", new Thickness(0, 2, 0, 16)); s.TextAlignment = TextAlignment.Center;
            col.Children.Add(v); col.Children.Add(s);

            int batch = BatchFixIds().Count;
            if (batch > 0)
            {
                var all = new Button { Style = (Style)FindResource("Primary"), Content = Loc.T("fx.all_btn", batch), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -4, 0, 16) };
                all.Click += (_, _) => FixAllNow();
                col.Children.Add(all);
            }

            var grid = new UniformGrid { Columns = 2 };
            foreach (var (title, cats) in Tiles) grid.Children.Add(Tile(title, cats));
            col.Children.Add(grid);
            if (ScoreTrend() is UIElement trend) col.Children.Add(trend);
            col.Children.Add(ActionRow(scanned: true, secondaryScan: batch > 0));
        }

        var card = Card(col);
        card.CornerRadius = new CornerRadius(16);
        return card;
    }

    /// <summary>The score of the last analyses as small bars, oldest on the left; nothing until there are at least two.</summary>
    UIElement? ScoreTrend()
    {
        var pts = ScoreHistory.Load().Take(10).Reverse().ToList();
        if (pts.Count < 2) return null;
        var sp = new StackPanel { Margin = new Thickness(6, 14, 6, 0) };
        string delta = pts[^1].Score == pts[^2].Score ? Loc.T("ui.trend_same")
            : Loc.T(pts[^1].Score > pts[^2].Score ? "ui.trend_up" : "ui.trend_down", Math.Abs(pts[^1].Score - pts[^2].Score));
        sp.Children.Add(Text(Loc.T("ui.trend", pts.Count) + "  ·  " + delta, 12.5, null, "Muted"));
        // fixed-width bars, so that two analyses do not give two huge blocks
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Height = 34, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < pts.Count; i++)
        {
            int s = pts[i].Score;
            bars.Children.Add(new Border
            {
                Width = 26, Background = Theme.Br(s >= 85 ? "Ok" : s >= 60 ? "Warn" : "Bad"), CornerRadius = new CornerRadius(3, 3, 0, 0), Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Bottom, Height = Math.Max(3, 34 * s / 100.0), Opacity = i == pts.Count - 1 ? 1 : 0.55,
                ToolTip = $"{pts[i].When:g} · {s}/100",
            });
        }
        sp.Children.Add(bars);
        return sp;
    }

    /// <summary>
    /// Analyze, Report and Copy live in the Diagnostic card, under the score. The three buttons are created once (the scan code enables
    /// and disables them), so each time the card is rebuilt they are moved into the new one.
    /// </summary>
    UIElement ActionRow(bool scanned, bool secondaryScan)
    {
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        // one main button per screen: "Fix everything" when it is shown, otherwise Analyze
        ScanBtn.Style = (Style)FindResource(secondaryScan ? "Btn" : "Primary");
        foreach (var b in scanned ? new[] { ScanBtn, SaveBtn, CopyBtn } : new[] { ScanBtn })
        {
            (VisualTreeHelper.GetParent(b) as Panel)?.Children.Remove(b);
            row.Children.Add(b);
        }
        return row;
    }

    Border Tile(string titleKey, string[] cats)
    {
        var items = results.Where(r => cats.Contains(r.Category)).ToList();
        int bad = items.Count(r => r.Status is Status.Fail or Status.Warn);
        bool fail = items.Any(r => r.Status == Status.Fail);
        string tone = fail ? "Bad" : bad > 0 ? "Warn" : "Ok";

        var dot = new Ellipse { Width = 12, Height = 12, Fill = Theme.Br(tone), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var text = new StackPanel();
        text.Children.Add(Text(Loc.T(titleKey), 14.5, FontWeights.SemiBold));
        text.Children.Add(Text(bad == 0 ? Loc.T("ui.tile_ok") : Loc.T("ui.tile_n", bad), 12.5, null, bad == 0 ? "Muted" : tone));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 12, 16, 12) };
        row.Children.Add(dot); row.Children.Add(text);

        return new Border
        {
            Background = Theme.Br("Soft"), CornerRadius = new CornerRadius(12), Margin = new Thickness(5),
            BorderThickness = new Thickness(1), BorderBrush = bad == 0 ? Theme.Br("Line") : Theme.Br(tone), Child = row,
        };
    }
}