using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PulseCheck;

/// <summary>The highlighted "automatic check" card at the top of the Diagnostic tab, and its first-launch offer.</summary>
public partial class MainWindow
{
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
        await ChooseAuto();
    }

    async Task ChooseAuto()
    {
        var pick = AutoSetupWindow.Ask(this, AutoOn ? autoFreq : null);
        if (pick is not { } f) return;
        var err = await Task.Run(() => AutoSchedule.Install(f));
        if (err != null)
        {
            MessageBox.Show(this, Loc.T("ac.failed", err), Loc.T("ac.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        autoOn = true; autoFreq = f;
        Render();
    }

    Border AutoCard()
    {
        bool on = AutoOn;
        var last = AutoCheck.Last();

        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(Text(Loc.T("ac.title"), 17, FontWeights.Bold));
        title.Children.Add(new Border
        {
            Background = Theme.Br(on ? "Ok" : "Accent"), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(10, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = Loc.T(on ? "ac.on" : "ac.new"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Theme.Br("On") },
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
