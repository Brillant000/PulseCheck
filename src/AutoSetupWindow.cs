using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PulseCheck;

/// <summary>
/// The window that offers the automatic check (shown once at first launch, and from the card afterwards):
/// what it does in two lines, three frequency cards, one button. Returns the chosen frequency, or null for "not now".
/// </summary>
public sealed class AutoSetupWindow : Window
{
    AutoFreq? chosen;
    bool desktop;
    CheckBox? deskBox;
    AutoFreq selected;
    readonly Dictionary<AutoFreq, (Border card, RadioButton radio)> options = new();

    public static string FreqName(AutoFreq f) => Loc.T(f switch { AutoFreq.Startup => "ac.f_startup", AutoFreq.Daily => "ac.f_daily", _ => "ac.f_weekly" });

    /// <param name="current">null when the check is off (first activation); otherwise the frequency now in use.</param>
    /// <summary>What the user picked: a frequency (null = not now) and, when offered, whether to put the icon on the Desktop.</summary>
    public readonly record struct Result(AutoFreq? Freq, bool Desktop);

    public static Result Ask(Window owner, AutoFreq? current, bool offerDesktop = false)
    {
        var w = new AutoSetupWindow(owner, current, offerDesktop);
        w.ShowDialog();
        return new Result(w.chosen, w.desktop);
    }

    /// <summary>Renders the window to a PNG (used to review the design without clicking).</summary>
    public static void Preview(Window owner, string path)
    {
        var w = new AutoSetupWindow(owner, null, true);
        w.Show(); w.UpdateLayout();
        var el = (FrameworkElement)w.Content;
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(w.Content as Visual ?? el);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using (var f = File.Create(path)) enc.Save(f);
        w.Close();
    }

    AutoSetupWindow(Window owner, AutoFreq? current, bool offerDesktop)
    {
        Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        foreach (var k in owner.Resources.Keys) Resources[k] = owner.Resources[k];   // same theme and button styles
        Title = Loc.T("ac.confirm_title"); Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        Background = Theme.Br("Bg"); Foreground = Theme.Br("Ink");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        selected = current ?? AutoFreq.Daily;

        var root = new StackPanel { Margin = new Thickness(26, 24, 26, 22) };

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var icon = new Border
        {
            Width = 52, Height = 52, CornerRadius = new CornerRadius(26), Background = Theme.Br("Accent"), VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = "🛡", FontSize = 25, Foreground = Theme.Br("On"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI") },
        };
        DockPanel.SetDock(icon, Dock.Left);
        var titles = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = Loc.T("ac.title"), FontSize = 21, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        head.Children.Add(icon); head.Children.Add(titles);
        root.Children.Add(head);

        root.Children.Add(new TextBlock { Text = Loc.T("ac.setup_intro"), FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Br("Muted"), Margin = new Thickness(0, 0, 0, 16) });
        root.Children.Add(new TextBlock { Text = Loc.T("ac.freq_title"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });

        foreach (var (f, title, desc, rec) in new[]
        {
            (AutoFreq.Startup, "ac.f_startup", "ac.f_startup_d", false),
            (AutoFreq.Daily, "ac.f_daily", "ac.f_daily_d", true),
            (AutoFreq.Weekly, "ac.f_weekly", "ac.f_weekly_d", false),
        })
            root.Children.Add(Option(f, Loc.T(title), Loc.T(desc), rec));

        root.Children.Add(new TextBlock
        {
            Text = Loc.T("ac.confirm_body", PackageInfo.VisiblePath(AutoCheck.Dir)), FontSize = 12, TextWrapping = TextWrapping.Wrap,
            Foreground = Theme.Br("Muted"), Margin = new Thickness(0, 6, 0, 18),
        });

        if (offerDesktop)
        {
            deskBox = new CheckBox { Content = Loc.T("ac.desktop_opt"), IsChecked = true, Margin = new Thickness(0, 0, 0, 16), Foreground = Theme.Br("Ink"), FontSize = 13.5 };
            root.Children.Add(deskBox);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var later = new Button { Content = Loc.T("ac.setup_later"), Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, 10, 0), IsCancel = true };
        later.Click += (_, _) => { desktop = deskBox?.IsChecked == true; Close(); };
        var yes = new Button { Content = Loc.T(current == null ? "ac.setup_yes" : "ac.setup_save"), Style = (Style)FindResource("Primary"), Margin = new Thickness(0), IsDefault = true };
        yes.Click += (_, _) => { chosen = selected; desktop = deskBox?.IsChecked == true; Close(); };
        buttons.Children.Add(later); buttons.Children.Add(yes);
        root.Children.Add(buttons);

        Content = root;
        Refresh();
    }

    Border Option(AutoFreq f, string title, string desc, bool recommended)
    {
        var rb = new RadioButton { GroupName = "freq", IsChecked = f == selected, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 12, 0) };
        rb.Checked += (_, _) => { selected = f; Refresh(); };

        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold });
        if (recommended)
            line.Children.Add(new Border
            {
                Background = Theme.Br("Ok"), CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(9, 1, 0, 0),
                Child = new TextBlock { Text = Loc.T("ac.rec"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Theme.Br("On") },
            });
        var text = new StackPanel();
        text.Children.Add(line);
        text.Children.Add(new TextBlock { Text = desc, FontSize = 12.5, Foreground = Theme.Br("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

        var row = new DockPanel { Margin = new Thickness(14, 11, 14, 11) };
        DockPanel.SetDock(rb, Dock.Left);
        row.Children.Add(rb); row.Children.Add(text);

        var card = new Border { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 0, 8), Cursor = System.Windows.Input.Cursors.Hand, Child = row, Background = Theme.Br("Surface") };
        card.MouseLeftButtonUp += (_, _) => rb.IsChecked = true;
        options[f] = (card, rb);
        return card;
    }

    void Refresh()
    {
        foreach (var (f, (card, _)) in options)
        {
            bool on = f == selected;
            card.BorderBrush = Theme.Br(on ? "Accent" : "Line");
            card.Background = Theme.Br(on ? "Soft" : "Surface");
        }
    }
}
