using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PulseCheck;

/// <summary>The highlighted "automatic check" card at the top of the Diagnostic tab, and its first-launch offer.</summary>
public partial class MainWindow
{
    bool autoView;
    bool? autoOn;
    AutoFreq? autoFreq;
    bool AutoOn => (autoOn ??= LoadAuto()) == true;

    bool LoadAuto() { autoFreq = AutoSchedule.Current(); return autoFreq != null; }

    /// <summary>Remembers that the offer was shown, so it appears once only.</summary>
    static string IntroMarker => Path.Combine(Path.GetDirectoryName(CrashLog.FilePath)!, "auto-check-offered.txt");

    /// <summary>First launch: offer the automatic check once (a later click on the card reopens it).</summary>
    async Task OfferAutoOnFirstLaunch()
    {
        try
        {
            if (File.Exists(IntroMarker) || AutoOn) return;
            Directory.CreateDirectory(Path.GetDirectoryName(IntroMarker)!);
            File.WriteAllText(IntroMarker, DateTime.Now.ToString("s"));
        }
        catch { return; }
        await ChooseAuto(first: true);
    }

    /// <summary>Opened by Windows at sign-in with "launch at startup" on: also run the automatic check, when it is due.</summary>
    async void BackgroundCheckAtLogon()
    {
        try
        {
            var f = AppSettings.Current.AutoFreq;
            if (f is AutoFreq.Startup or AutoFreq.Daily) await AutoCheck.RunAsync(f == AutoFreq.Daily, notify: true);
        }
        catch (Exception e) { CrashLog.Write(e, "logon check"); }
    }

    async Task ChooseAuto(bool first = false)
    {
        var res = AutoSetupWindow.Ask(this, AutoOn ? autoFreq : null, first);
        if (first && res.Desktop)
        {
            DesktopShortcut.Set(true);
        }
        if (res.Freq is not { } f) { if (first) Render(); return; }
        var err = await Task.Run(() => AutoSchedule.Install(f));
        if (err != null)
        {
            MessageBox.Show(this, Loc.T("ac.failed", err), Loc.T("ac.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        autoOn = true; autoFreq = f;
        Render();
    }

    /// <summary>Side menu entry: an icon and the label, plus a small green dot when the automatic check is on.</summary>
    static UIElement NavContent(string glyph, string label, bool dot = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Width = 26, VerticalAlignment = VerticalAlignment.Center,
        });
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        if (dot) row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Theme.Br("Ok"), Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    UIElement AutoTabContent() => NavContent("", Loc.T("ac.tab"), AutoOn);

    void RenderAuto()
    {
        ResultsPanel.Children.Add(AutoCard());
        var recent = AutoCheck.Recent(5);
        if (recent.Count == 0) return;
        ResultsPanel.Children.Add(Text(Loc.T("ac.recent"), 16, FontWeights.SemiBold, "Ink", new Thickness(2, 6, 0, 8)));
        var list = new StackPanel();
        for (int i = 0; i < recent.Count; i++)
        {
            var e = recent[i];
            var row = new DockPanel { Margin = new Thickness(16, 10, 16, 10) };
            var open = new Button { Content = Loc.T("ac.open"), Style = (Style)FindResource("Btn"), Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(12, 5, 12, 5) };
            open.Click += (_, _) => AutoCheck.Open(e.Path);
            DockPanel.SetDock(open, Dock.Right);
            var score = new TextBlock { Text = e.Score + "/100", FontSize = 15, FontWeight = FontWeights.Bold, Width = 80, VerticalAlignment = VerticalAlignment.Center, Foreground = Theme.Br(e.Score >= 85 ? "Ok" : e.Score >= 60 ? "Warn" : "Bad") };
            DockPanel.SetDock(score, Dock.Left);
            row.Children.Add(open); row.Children.Add(score);
            row.Children.Add(new TextBlock { Text = e.When.ToString("f"), VerticalAlignment = VerticalAlignment.Center, Foreground = Theme.Br("Muted") });
            list.Children.Add(row);
            if (i < recent.Count - 1) list.Children.Add(new Border { Height = 1, Background = Theme.Br("Line") });
        }
        ResultsPanel.Children.Add(Card(list));
    }

    Border AutoCard()
    {
        bool on = AutoOn;
        var last = AutoCheck.Last();

        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(Text(Loc.T("ac.title"), 17, FontWeights.Bold));
        if (on)
            title.Children.Add(new Border
            {
                Background = Theme.Br("Ok"), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(10, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = Loc.T("ac.on"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Theme.Br("On") },
            });

        var body = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
        body.Children.Add(title);
        body.Children.Add(Text(Loc.T("ac.desc"), 13.5, null, "Ink", new Thickness(0, 6, 0, 0)));
        if (on && autoFreq is { } fq)
            body.Children.Add(Text(Loc.T("ac.freq_now", AutoSetupWindow.FreqName(fq)), 12.5, FontWeights.SemiBold, "Ok", new Thickness(0, 8, 0, 0)));
        string status = last != null ? Loc.T("ac.last", last.When.ToString("g"), last.Score) : Loc.T(on ? "ac.none" : "ac.off");
        body.Children.Add(Text(status, 12.5, on ? FontWeights.Normal : FontWeights.SemiBold, "Muted", new Thickness(0, on ? 2 : 8, 0, 0)));

        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        Button Btn(string key, string style, Action click)
        {
            var b = new Button { Content = Loc.T(key), Style = (Style)FindResource(style) };
            b.Click += (_, _) => click();
            buttons.Children.Add(b);
            return b;
        }
        if (!on) Btn("ac.enable", "Primary", async () => await ChooseAuto());
        else
        {
            Btn("ac.change", "Btn", async () => await ChooseAuto());
            Btn("ac.disable", "Btn", () => { AutoSchedule.Remove(); autoOn = false; autoFreq = null; Render(); });
        }
        if (last != null) Btn("ac.open", "Btn", () => AutoCheck.Open(last.Path));
        if (Directory.Exists(AutoCheck.Dir))
            Btn("ac.folder", "Btn", () => { try { Process.Start(new ProcessStartInfo(AutoCheck.Dir) { UseShellExecute = true }); } catch { } });
        body.Children.Add(buttons);

        var icon = new Border
        {
            Width = 54, Height = 54, CornerRadius = new CornerRadius(27), Background = Theme.Br(on ? "Ok" : "Accent"),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = on ? "✓" : "🛡", FontSize = 26, Foreground = Theme.Br("On"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI") },
        };
        var row = new DockPanel { Margin = new Thickness(20) };
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon); row.Children.Add(body);

        var card = Card(row);
        card.Background = Theme.Br("Soft");
        card.BorderBrush = Theme.Br(on ? "Ok" : "Accent");
        card.BorderThickness = new Thickness(2);
        card.CornerRadius = new CornerRadius(14);
        return card;
    }
}
