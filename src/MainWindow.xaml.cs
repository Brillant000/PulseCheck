using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PulseCheck;

public partial class MainWindow : Window
{
    List<CheckResult> results = new();
    List<CheckResult> rawResults = new();           // the scan as it came out, before the findings the user ignored are set aside
    HardwareInfo? hw;
    Usage usage = Usage.Gaming;
    bool solutions;
    readonly List<Applied> applied = new();
    readonly HashSet<string> doneFix = new();
    sealed record Applied(Fix Fix, FixOutcome Outcome);
    readonly string[] cli = Environment.GetCommandLineArgs();
    static readonly string Ver = typeof(MainWindow).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

    string? Arg(string name) { var i = Array.IndexOf(cli, name); return i >= 0 && i + 1 < cli.Length ? cli[i + 1] : null; }
    bool Has(string name) => cli.Contains(name);

    RadioButton? viewScan, viewSol, viewAuto, viewSettings;
    readonly Dictionary<Usage, RadioButton> profileButtons = new();

    public MainWindow()
    {
        InitializeComponent();
        if (Arg("--screenshot") != null || Arg("--auto-preview") != null)
        {
            // capture modes render the window without ever showing it on the user's screen
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000; ShowInTaskbar = false;
        }
        Theme.Load();
        if (Arg("--theme") is string th) Theme.Dark = th == "dark";
        Loc.Set(Arg("--lang") ?? Loc.Detect());
        solutions = Arg("--view") == "solutions";
        autoView = Arg("--view") == "auto";
        settingsView = Arg("--view") == "settings";
        speedView = Arg("--view") == "speed";
        toolView = Arg("--view") is "clean" or "drivers" or "premium" ? Arg("--view") : null;
        if (Has("--paywall-preview"))   // documentation only: shows the trial-ended screen without saving anything
        {
            Licensing.EnabledOverride = true; AppSettings.Current.TrialStartUtc = DateTime.UtcNow.AddDays(-40); license = LicenseState.Locked;
        }
        if (Enum.TryParse<Usage>(Arg("--profile"), true, out var up)) usage = up;
        VersionText.Text = "v" + Ver;
        BuildLangPanel();
        BuildViewPanel();
        BuildProfilePanel();
        ApplyTheme();
        SpeedBox.IsChecked = AppSettings.Current.IncludeSpeed;
        ApplyLanguage();
        Render();
        if (Arg("--screenshot") == null && AutoOn && autoFreq is { } keep) _ = Task.Run(() => { if (AutoSchedule.NeedsRefresh()) AutoSchedule.Install(keep, removeOnFailure: false); });

        Loaded += async (_, _) =>
        {
            var shot = Arg("--screenshot");
            if (Arg("--auto-preview") is string ap) { AutoSetupWindow.Preview(this, ap); Application.Current.Shutdown(); return; }
            if (shot == null)
            {
                if (App.StartedAtLogon) { BackgroundCheckAtLogon(); return; }   // opened by Windows: no offer window
                await RefreshLicense();
                await OfferAutoOnFirstLaunch();
                return;
            }
            SpeedBox.IsChecked = Has("--speed");
            if (Arg("--size") is string sz && sz.Split('x') is [var sw, var sh] && double.TryParse(sw, out var wantW) && double.TryParse(sh, out var wantH))
            {
                // the screenshot is taken of the window content: size the window so that content is exactly WxH
                Width = wantW + (ActualWidth - Root.ActualWidth); Height = wantH + (ActualHeight - Root.ActualHeight);
                UpdateLayout(); await Task.Delay(400);
            }
            await ScanAsync();
            if (Has("--speed-run")) await RunSpeedAsync();   // documentation captures: a real speed test, then the picture
            if (Arg("--profile") != null) { usage = Enum.Parse<Usage>(Arg("--profile")!, true); SelectProfile(); Render(); }
            if (Arg("--fix-preview") is string fid && Arg("--fix-out") is string fout && Fixes.Create(fid) is Fix pf)
            {
                FixDialog.Preview(this, pf, hw, fout);
                Application.Current.Shutdown();
                return;
            }
            if (double.TryParse(Arg("--scroll"), out var off)) Scroller.ScrollToVerticalOffset(off);
            await Task.Delay(700);
            Shot(shot);
            Application.Current.Shutdown();
        };
    }

    // ------------------------------------------------------------------ chrome
    void BuildLangPanel() => LangBtn.Content = NavContent("", Loc.T("ui.language"));

    /// <summary>The "Languages" button opens a small menu with the four languages, the current one ticked.</summary>
    void Lang_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = LangBtn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var code in Loc.Codes)
        {
            var c = code;
            var item = new MenuItem { Header = Loc.Names[c], IsCheckable = false, IsChecked = c == Loc.Current, FontSize = 13.5 };
            item.Click += (_, _) => { Loc.Set(c); ApplyLanguage(); Render(); };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    RadioButton Seg(string group, bool on, Action onChecked, string style = "Seg")
    {
        var rb = new RadioButton { GroupName = group, Style = (Style)FindResource(style), IsChecked = on };
        rb.Checked += (_, _) => onChecked();
        return rb;
    }

    void BuildViewPanel()
    {
        void Go(bool sol, bool auto, bool speed, bool set, string? tool = null) { solutions = sol; autoView = auto; speedView = speed; settingsView = set; toolView = tool; ApplyLanguage(); Render(); }
        viewScan = Seg("view", !solutions && !autoView && !speedView && !settingsView && toolView == null, () => Go(false, false, false, false), "Nav");
        viewSol = Seg("view", solutions, () => Go(true, false, false, false), "Nav");
        viewAuto = Seg("view", autoView, () => Go(false, true, false, false), "Nav");
        viewSpeed = Seg("view", speedView, () => Go(false, false, true, false), "Nav");
        viewClean = Seg("view", toolView == "clean", () => Go(false, false, false, false, "clean"), "Nav");
        viewDrivers = Seg("view", toolView == "drivers", () => Go(false, false, false, false, "drivers"), "Nav");
        viewSettings = Seg("view", settingsView, () => Go(false, false, false, true), "Nav");
        viewSettings.Margin = new Thickness(0);
        viewPremium = Seg("view", toolView == "premium", () => Go(false, false, false, false, "premium"), "Nav");
        viewPremium.Margin = new Thickness(0, 0, 0, 2);
        foreach (var v in new[] { viewScan, viewDrivers, viewAuto, viewSpeed, viewClean, viewSol }) ViewPanel.Children.Add(v);
        SettingsHost.Children.Add(viewPremium);           // "Go Premium" just above Settings, which sits at the bottom of the menu
        SettingsHost.Children.Add(viewSettings);
    }

    void BuildProfilePanel()
    {
        foreach (var u in new[] { Usage.Gaming, Usage.Creator, Usage.Work, Usage.Dev })
        {
            var rb = Seg("profile", u == usage, () => { }); // handler replaced below
            var uu = u;
            rb.Checked += (_, _) => { usage = uu; Render(); };
            profileButtons[u] = rb;
            ProfilePanel.Children.Add(rb);
        }
    }

    void SelectProfile() { if (profileButtons.TryGetValue(usage, out var rb)) rb.IsChecked = true; }

    void ApplyTheme()
    {
        foreach (var k in Theme.Keys) Resources[k] = Theme.Br(k);
        Ring.InvalidateVisual();
        UpdateAdminChip();
    }

    /// <summary>The pill at the top right: green and informative as administrator, amber and clickable when the PC is checked with limited rights.</summary>
    void UpdateAdminChip()
    {
        if (AdminBtn == null) return;
        bool admin = Scanner.IsAdmin;
        AdminBtn.Content = admin ? "✓  " + Loc.T("ui.admin_on") : "🛡  " + Loc.T("ui.admin_limited");
        AdminBtn.BorderBrush = Theme.Br(admin ? "Ok" : "Warn");
        AdminBtn.Foreground = Theme.Br(admin ? "Ok" : "Warn");
        AdminBtn.IsHitTestVisible = !admin;
        AdminBtn.Cursor = admin ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand;
    }

    void ApplyLanguage()
    {
        Tagline.Text = Loc.T("ui.tagline");
        ScanBtn.Content = Loc.T(results.Count == 0 ? "ui.scan" : "ui.rescan");
        SpeedBox.Content = Loc.T("ui.speed");
        SaveBtn.Content = Loc.T("ui.save");
        CopyBtn.Content = Loc.T("ui.copy");
        UpdateAdminChip();
        ScoreLabel.Text = Loc.T("ui.score");
        ThemeBtn.ToolTip = Loc.T("ui.theme");
        LangBtn.Content = NavContent("", Loc.T("ui.language"));
        if (viewScan != null) viewScan.Content = NavContent("", Loc.T("a.ui.tab_scan"));
        if (viewSol != null) viewSol.Content = NavContent("", Loc.T("a.ui.tab_adv"));
        if (viewAuto != null) viewAuto.Content = AutoTabContent();
        if (viewSpeed != null) viewSpeed.Content = NavContent("", Loc.T("ui.speedtest"));
        if (viewPremium != null) viewPremium.Content = NavContent("", Loc.T("ui.premium"));
        if (viewClean != null) viewClean.Content = NavContent("", Loc.T("ui.clean"));
        if (viewDrivers != null) viewDrivers.Content = NavContent("", Loc.T("ui.drivers"));
        if (viewSettings != null) viewSettings.Content = NavContent("", Loc.T("ui.settings"));
        ProfileLabel.Text = Loc.T("a.ui.profile");
        foreach (var (u, rb) in profileButtons) rb.Content = Loc.T(Advisor.ProfileKey(u));
        ProfileBar.Visibility = solutions ? Visibility.Visible : Visibility.Collapsed;
        PrivacyText.Text = Loc.T("ui.privacy") + (Scanner.IsAdmin ? "" : "  " + Loc.T("ui.not_admin"));
    }

    void Theme_Click(object sender, RoutedEventArgs e) { Theme.Dark = !Theme.Dark; Theme.Save(); ApplyTheme(); Render(); }

    async void Scan_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    async Task ScanAsync()
    {
        ScanBtn.IsEnabled = false; SaveBtn.IsEnabled = false; CopyBtn.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible; Progress.Value = 0;
        var prog = new Progress<(int i, int n, string label)>(p =>
        {
            Progress.Maximum = p.n; Progress.Value = p.i; ProgressText.Text = Loc.T(p.label);
        });
        var scanner = new Scanner { Speed = SpeedBox.IsChecked == true };
        try
        {
            rawResults = await scanner.RunAsync(prog);
            results = Scanner.ApplyIgnores(rawResults, AppSettings.Current.IgnoredChecks);
            if (Arg("--screenshot") == null) ScoreHistory.Add(DateTime.Now, Scanner.Score(results));
            hw = scanner.Hardware;
            if (Arg("--profile") == null) { usage = HardwareProbe.GuessUsage(hw); SelectProfile(); }
        }
        finally
        {
            ScanBtn.IsEnabled = true; SaveBtn.IsEnabled = CopyBtn.IsEnabled = results.Count > 0;
            ProgressPanel.Visibility = Visibility.Collapsed;
        }
        ApplyLanguage();
        Render();
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { FileName = $"PulseCheck-{DateTime.Now:yyyyMMdd-HHmm}", Filter = "PDF (*.pdf)|*.pdf|HTML (*.html)|*.html", DefaultExt = ".pdf" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            if (string.Equals(Path.GetExtension(dlg.FileName), ".html", StringComparison.OrdinalIgnoreCase))
                File.WriteAllText(dlg.FileName, Report.Build(results, PremiumLocked ? null : hw, usage), new UTF8Encoding(true));
            else
                File.WriteAllBytes(dlg.FileName, PdfReport.Build(results, PremiumLocked ? null : hw, usage));
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "PulseCheck", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
    }

    async void Copy_Click(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"PulseCheck {Ver} — {Loc.T("ui.score")}: {Scanner.Score(results)}/100");
        foreach (var r in results.Where(r => r.Status is Status.Fail or Status.Warn).OrderBy(r => r.Status))
            sb.AppendLine($"[{Loc.T(r.Status == Status.Fail ? "s.fail" : "s.warn")}] {r.Name.Text}: {r.Detail.Text}" + (r.Fix != null ? $" -> {r.Fix.Text}" : ""));
        if (hw != null && !PremiumLocked)
            foreach (var s in Advisor.Sorted(Advisor.Build(hw, usage)).Take(5))
                sb.AppendLine($"* {s.Title.Text}: {s.Action.Text}");
        try { Clipboard.SetText(sb.ToString()); CopyBtn.Content = Loc.T("ui.copied"); await Task.Delay(1600); }
        catch { /* clipboard busy */ }
        CopyBtn.Content = Loc.T("ui.copy");
    }

    void ScreenTest_Click(object sender, RoutedEventArgs e) => new ScreenTestWindow().Show();

    void Admin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch { /* UAC prompt declined */ }
    }

    void Shot(string path)
    {
        UpdateLayout();
        var rtb = new RenderTargetBitmap((int)Root.ActualWidth, (int)Root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(Root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var f = File.Create(path);
        enc.Save(f);
    }

    // ------------------------------------------------------------------ rendering helpers
    static Border Card(UIElement child) => new()
    {
        Background = Theme.Br("Surface"), BorderBrush = Theme.Br("Line"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 14), Child = child,
        Effect = Theme.Dark ? null : new DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.06 },
    };

    static TextBlock Text(string s, double size = 13.5, FontWeight? w = null, string color = "Ink", Thickness? m = null) => new()
    {
        Text = s, FontSize = size, FontWeight = w ?? FontWeights.Normal, Foreground = Theme.Br(color),
        TextWrapping = TextWrapping.Wrap, Margin = m ?? new Thickness(0),
    };

    static Border Badge(Status s) => new()
    {
        Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Theme.ForStatus(s),
        VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left,
        Child = new TextBlock
        {
            Text = s switch { Status.Ok => "✓", Status.Warn => "!", Status.Fail => "✕", _ => "i" },
            Foreground = Theme.Br("On"), FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    void Render()
    {
        ResultsPanel.Children.Clear();
        Ring.SetScore(results.Count > 0 ? Scanner.Score(results) : null);
        if (PremiumLocked && (solutions || speedView)) { ResultsPanel.Children.Add(PaywallCard()); return; }
        if (solutions) { RenderSolutions(); return; }
        if (autoView) { RenderAuto(); return; }
        if (speedView) { RenderSpeed(); return; }
        if (toolView == "clean") { RenderClean(); return; }
        if (toolView == "drivers") { RenderDrivers(); return; }
        if (toolView == "premium") { RenderPremium(); return; }
        if (settingsView) { RenderSettings(); return; }
        ResultsPanel.Children.Add(Hero());
        RenderDiagnostic();
    }

    // ------------------------------------------------------------------ diagnostic view
    void RenderDiagnostic()
    {
        if (results.Count == 0) return;

        RenderApplied();

        var attention = results.Where(r => r.Status is Status.Fail or Status.Warn).OrderBy(r => r.Status).ToList();
        ResultsPanel.Children.Add(Text(Loc.T("ui.attention"), 16, FontWeights.SemiBold, "Ink", new Thickness(2, 6, 0, 8)));
        if (attention.Count == 0)
        {
            var g = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 16, 18, 16) };
            g.Children.Add(Badge(Status.Ok));
            g.Children.Add(Text(Loc.T("ui.allgood"), 14.5, FontWeights.SemiBold, "Ink", new Thickness(14, 3, 0, 0)));
            ResultsPanel.Children.Add(Card(g));
        }
        else
        {
            var list = new StackPanel();
            for (int i = 0; i < attention.Count; i++) list.Children.Add(Row(attention[i], i == attention.Count - 1));
            ResultsPanel.Children.Add(Card(list));
        }

        foreach (var g in results.GroupBy(r => r.Category))
        {
            ResultsPanel.Children.Add(Text(Loc.T(g.Key), 16, FontWeights.SemiBold, "Ink", new Thickness(2, 6, 0, 8)));
            var list = new StackPanel();
            var items = g.OrderBy(r => r.Status).ToList();
            for (int i = 0; i < items.Count; i++) list.Children.Add(Row(items[i], i == items.Count - 1));
            ResultsPanel.Children.Add(Card(list));
        }
    }

    // ------------------------------------------------------------------ fixes
    Button SmallBtn(string text, bool primary)
    {
        var b = new Button { Content = text, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        b.Style = (Style)FindResource(primary ? "Primary" : "Btn");
        if (primary) b.Padding = new Thickness(14, 6, 14, 6);
        return b;
    }

    /// <summary>The action control of a finding: Fix (we change it), Open (Windows page), or Done.</summary>
    UIElement? ActionFor(string? fixId, string? openUri)
    {
        if (fixId != null)
        {
            if (doneFix.Contains(fixId)) return Text("✓ " + Loc.T("fx.done"), 13, FontWeights.SemiBold, "Ok", new Thickness(12, 5, 0, 0));
            var b = SmallBtn(Loc.T("fx.btn"), true);
            b.Click += (_, _) => RunFix(fixId);
            return b;
        }
        if (openUri != null)
        {
            var b = SmallBtn(Loc.T("fx.open"), false);
            b.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(openUri) { UseShellExecute = true }); } catch { } };
            return b;
        }
        return null;
    }

    async void RunFix(string id)
    {
        var fix = Fixes.Create(id);
        if (fix == null) return;
        if (!FixDialog.Confirm(this, fix, hw)) return;
        fix.CaptureSelection();   // read the dialog on the UI thread; Apply runs on a background thread

        FixOutcome o;
        try { o = await Task.Run(() => fix.Apply(hw)); }
        catch (Exception e) { o = new FixOutcome(false, new Msg("fx.failed", e.Message)); }

        if (o.Ok)
        {
            FixLog.Write("APPLY", fix.Id, fix.Title.Text);
            applied.Add(new Applied(fix, o));
            doneFix.Add(id);
        }
        else
        {
            FixLog.Write("FAILED", fix.Id, o.Error?.Text ?? "");
            FixDialog.Info(this, fix.Title.Text, o.Error?.Text ?? "?");
        }
        Render();
    }

    void UndoFix(Applied a)
    {
        try { a.Outcome.Undo?.Invoke(); FixLog.Write("UNDO", a.Fix.Id, a.Fix.Title.Text); }
        catch (Exception e) { FixLog.Write("UNDOERR", a.Fix.Id, e.Message); }
        applied.Remove(a); doneFix.Remove(a.Fix.Id);
        Render();
    }

    void RenderApplied()
    {
        if (applied.Count == 0) return;
        ResultsPanel.Children.Add(Text(Loc.T("fx.changes"), 16, FontWeights.SemiBold, "Ink", new Thickness(2, 6, 0, 8)));
        var list = new StackPanel { Margin = new Thickness(0) };
        for (int i = 0; i < applied.Count; i++)
        {
            var a = applied[i];
            var row = new DockPanel { Margin = new Thickness(16, 11, 16, 11) };
            if (a.Outcome.Undo != null)
            {
                var undo = SmallBtn(Loc.T("fx.undo"), false); undo.Margin = new Thickness(12, 0, 0, 0);
                undo.Click += (_, _) => UndoFix(a);
                DockPanel.SetDock(undo, Dock.Right);
                row.Children.Add(undo);
            }
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(Badge(Status.Ok));
            var txt = new StackPanel { Margin = new Thickness(14, 2, 0, 0) };
            txt.Children.Add(Text(a.Fix.Title.Text, 13.5, FontWeights.SemiBold));
            if (a.Outcome.Note != null) txt.Children.Add(Text(a.Outcome.Note.Text, 12.5, null, "Muted"));
            left.Children.Add(txt);
            row.Children.Add(left);
            list.Children.Add(new Border { BorderBrush = Theme.Br("Line"), BorderThickness = new Thickness(0, 0, 0, i == applied.Count - 1 ? 0 : 1), Child = row });
        }
        list.Children.Add(Text(Loc.T("fx.rescan") + "  " + Loc.T("fx.log", PackageInfo.VisiblePath(FixLog.FilePath)), 11.5, null, "Muted", new Thickness(16, 0, 16, 12)));
        ResultsPanel.Children.Add(Card(list));
    }

    /// <summary>Sets a finding aside (or brings it back): it stops counting in the score, and stays so at the next analyses.</summary>
    void ToggleIgnore(CheckResult r)
    {
        var s = AppSettings.Current; var key = Scanner.CheckKey(r);
        if (!s.IgnoredChecks.Remove(key)) s.IgnoredChecks.Add(key);
        s.Save();
        results = Scanner.ApplyIgnores(rawResults, s.IgnoredChecks);
        Render();
    }

    UIElement Row(CheckResult r, bool last)
    {
        var g = new Grid { Margin = new Thickness(16, 11, 16, 11) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var name = Text(r.Name.Text, 13.5, FontWeights.SemiBold, "Ink", new Thickness(0, 3, 14, 0));
        Grid.SetColumn(name, 1);

        var detail = new StackPanel { Margin = new Thickness(0, 3, 0, 0) };
        detail.Children.Add(Text(r.Detail.Text, 13.5, null, "Muted"));
        if (r.Fix != null) detail.Children.Add(Text("→ " + r.Fix.Text, 12.5, null, "Fix", new Thickness(0, 4, 0, 0)));
        string whyKey = "why." + r.Name.Key, why = Loc.T(whyKey);
        if (r.Status is Status.Warn or Status.Fail && why != whyKey)
            detail.Children.Add(Text("ⓘ  " + why, 12, null, "Muted", new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(detail, 2);

        g.Children.Add(Badge(r.Status)); g.Children.Add(name); g.Children.Add(detail);
        var action = ActionFor(Fixes.ForCheck(r), Fixes.OpenTargetForCheck(r));
        var side = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        if (action != null) side.Children.Add(action);
        bool ignored = AppSettings.Current.IgnoredChecks.Contains(Scanner.CheckKey(r));
        if (r.Status is Status.Warn or Status.Fail || ignored)
        {
            var ig = new Button
            {
                Content = Loc.T(ignored ? "ui.unignore" : "ui.ignore"), Style = (Style)FindResource("Btn"), FontSize = 11.5, Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(12, 6, 0, 0), Opacity = 0.8, ToolTip = Loc.T("ui.ignore_tip"),
            };
            ig.Click += (_, _) => ToggleIgnore(r);
            side.Children.Add(ig);
        }
        Grid.SetColumn(side, 3); g.Children.Add(side);
        return new Border { BorderBrush = Theme.Br("Line"), BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1), Child = g };
    }

    // ------------------------------------------------------------------ solutions view
    void RenderSolutions()
    {
        if (hw == null)
        {
            var sp = new StackPanel { Margin = new Thickness(24) };
            sp.Children.Add(Text(Loc.T("a.ui.scanfirst_title"), 19, FontWeights.SemiBold));
            sp.Children.Add(Text(Loc.T("a.ui.scanfirst"), 14, null, "Muted", new Thickness(0, 8, 0, 0)));
            ResultsPanel.Children.Add(Card(sp));
            return;
        }

        ResultsPanel.Children.Add(Text(Loc.T("a.ui.hint"), 13, null, "Muted", new Thickness(2, 0, 0, 14)));
        var all = Advisor.Sorted(Advisor.Build(hw, usage));
        if (all.Count == 0)
        {
            var g = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 16, 18, 16) };
            g.Children.Add(Badge(Status.Ok));
            g.Children.Add(Text(Loc.T("a.ui.none"), 14.5, FontWeights.SemiBold, "Ink", new Thickness(14, 3, 0, 0)));
            ResultsPanel.Children.Add(Card(g));
        }

        var bestUp = AddBestInvestment(all);
        foreach (var (kind, key) in new[] { (SugKind.Quick, "a.sec.quick"), (SugKind.Settings, "a.sec.settings"), (SugKind.Upgrade, bestUp != null ? "a.sec.other" : "a.sec.upgrade") })
        {
            var group = all.Where(s => s.Kind == kind && s != bestUp).ToList();
            if (group.Count == 0) continue;
            ResultsPanel.Children.Add(Text(Loc.T(key), 16, FontWeights.SemiBold, "Ink", new Thickness(2, 6, 0, 8)));
            foreach (var s in group) ResultsPanel.Children.Add(SuggestionCard(s));
        }

        ResultsPanel.Children.Add(Text(Loc.T("a.ui.estimate", GpuDb.Instance.AsOf), 11.5, null, "Muted", new Thickness(2, 4, 0, 10)));
    }

    static Border Chip(string text, string color)
    {
        return new Border
        {
            Background = Theme.Br("Soft"), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(6, 0, 0, 0),
            Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.Br(color) },
        };
    }

    UIElement SuggestionCard(Suggestion s)
    {
        var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };

        var head = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };
        var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(chips, Dock.Right);
        if (s.Gain != null) chips.Children.Add(Chip(Loc.T(s.Gain), "Ok"));
        chips.Children.Add(s.Cost == 0 ? Chip(Loc.T("a.cost.0"), "Ok") : Chip(new string('$', s.Cost), "Muted"));
        head.Children.Add(chips);
        head.Children.Add(Text(s.Title.Text, 15.5, FontWeights.SemiBold));
        sp.Children.Add(head);

        for (int i = 0; i < s.Because.Count; i++)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var letter = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Theme.Br("Soft"),
                VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 0),
                Child = new TextBlock { Text = ((char)('A' + i)).ToString(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Theme.Br("Muted"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            var t = Text(s.Because[i].Text, 13.5, null, "Muted"); Grid.SetColumn(t, 1);
            row.Children.Add(letter); row.Children.Add(t);
            sp.Children.Add(row);
        }

        var action = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), FontSize = 14 };
        action.Inlines.Add(new Run("→  ") { Foreground = Theme.Br("Accent"), FontWeight = FontWeights.Bold });
        action.Inlines.Add(new Run(s.Action.Text) { Foreground = Theme.Br("Ink"), FontWeight = FontWeights.SemiBold });
        sp.Children.Add(action);

        if (s.Notes.Count > 0)
        {
            sp.Children.Add(Text(Loc.T("a.ui.check"), 11.5, FontWeights.SemiBold, "Muted", new Thickness(0, 10, 0, 2)));
            foreach (var n in s.Notes) sp.Children.Add(Text("• " + n.Text, 12.5, null, "Muted", new Thickness(0, 0, 0, 1)));
        }

        if ((s.FixId != null && !PackageInfo.Blocks(s.FixId)) || s.OpenUri != null)
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            if (s.FixId != null && !PackageInfo.Blocks(s.FixId))
            {
                var fx = ActionFor(s.FixId, null);
                if (fx is Button fb) fb.Margin = new Thickness(0, 0, 8, 0);
                if (fx is TextBlock ft) ft.Margin = new Thickness(0, 5, 12, 0);
                if (fx != null) bar.Children.Add(fx);
            }
            if (s.OpenUri != null)
            {
                var b = SmallBtn(Loc.T("a.ui.open"), false); b.Margin = new Thickness(0);
                var uri = s.OpenUri;
                b.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { } };
                bar.Children.Add(b);
            }
            sp.Children.Add(bar);
        }
        return Card(sp);
    }
}
