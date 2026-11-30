using System.Windows;
using System.Windows.Controls;

namespace PulseCheck;

/// <summary>The Cleanup and Drivers tabs.</summary>
public partial class MainWindow
{
    string? toolView;
    RadioButton? viewClean, viewDrivers;

    // ---------------------------------------------------------------- disk cleanup
    List<CleanCategory> cleanCats = new();
    readonly Dictionary<string, CleanScan> cleanSizes = new();
    readonly HashSet<string> cleanOff = new() { "recycle" };   // categories not ticked: the Recycle Bin is never emptied unless the user ticks it
    bool cleanScanned, cleanBusy;
    long? cleanFreed;
    string? cleanLog;

    bool CleanUsable(CleanCategory c) => !c.NeedsAdmin || Scanner.IsAdmin;

    async Task ScanCleanAsync()
    {
        cleanBusy = true; cleanFreed = null; Render();
        cleanCats = DiskCleanup.Categories();
        var sizes = await Task.Run(() => cleanCats.Where(CleanUsable).ToDictionary(c => c.Id, c => c.Scan()));
        cleanSizes.Clear(); foreach (var kv in sizes) cleanSizes[kv.Key] = kv.Value;
        cleanScanned = true; cleanBusy = false;
        if (toolView == "clean") Render();
    }

    async void CleanNow()
    {
        var chosen = cleanCats.Where(c => CleanUsable(c) && !cleanOff.Contains(c.Id) && cleanSizes.TryGetValue(c.Id, out var s) && s.Bytes > 0).ToList();
        long total = chosen.Sum(c => cleanSizes[c.Id].Bytes);
        if (chosen.Count == 0) return;
        var ask = MessageBox.Show(this, Loc.T("cl.confirm_body", DiskCleanup.FormatSize(total), string.Join(", ", chosen.Select(c => Loc.T(c.NameKey)))),
            Loc.T("cl.confirm_title"), MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ask != MessageBoxResult.Yes) return;
        cleanBusy = true; Render();
        var items = new List<(string category, string path, long bytes)>();
        var when = DateTime.Now;
        long freed = await Task.Run(() =>
        {
            long sum = 0;
            foreach (var c in chosen)
            {
                long before = items.Count, got = c.Clean((p, b) => { lock (items) items.Add((Loc.T(c.NameKey), p, b)); });
                sum += got;
                FixLog.Write("CLEAN", c.Id, $"{items.Count - before} / {DiskCleanup.FormatSize(got)}");
            }
            return sum;
        });
        cleanLog = CleanLog.Write(when, items, Loc.T("cl.log_title", when.ToString("g")));
        cleanFreed = freed; cleanBusy = false; cleanScanned = false;
        await ScanCleanAsync();
        cleanFreed = freed; if (toolView == "clean") Render();
    }

    void RenderClean()
    {
        ResultsPanel.Children.Add(Text(Loc.T("cl.title"), 18, FontWeights.Bold, "Ink", new Thickness(2, 0, 0, 4)));
        ResultsPanel.Children.Add(Text(Loc.T("cl.intro"), 13, null, "Muted", new Thickness(2, 0, 0, 12)));

        if (!cleanScanned && !cleanBusy && !Has("--screenshot")) { _ = ScanCleanAsync(); }
        if (cleanCats.Count == 0) cleanCats = DiskCleanup.Categories();

        var list = new StackPanel();
        for (int i = 0; i < cleanCats.Count; i++)
        {
            var c = cleanCats[i];
            bool usable = CleanUsable(c);
            cleanSizes.TryGetValue(c.Id, out var sz);
            var row = new DockPanel { Margin = new Thickness(16, 11, 16, 11), LastChildFill = true };
            var box = new CheckBox { IsChecked = usable && !cleanOff.Contains(c.Id), IsEnabled = usable && !cleanBusy, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            var id = c.Id;
            box.Checked += (_, _) => { cleanOff.Remove(id); Render(); };
            box.Unchecked += (_, _) => { cleanOff.Add(id); Render(); };
            DockPanel.SetDock(box, Dock.Left); row.Children.Add(box);

            string size = !usable ? Loc.T("cl.need_admin") : !cleanScanned ? "…" : DiskCleanup.FormatSize(sz.Bytes);
            var sizeTx = Text(size, 14, FontWeights.SemiBold, usable ? "Ink" : "Muted"); sizeTx.VerticalAlignment = VerticalAlignment.Center; sizeTx.TextAlignment = TextAlignment.Right; sizeTx.MinWidth = 110;
            DockPanel.SetDock(sizeTx, Dock.Right); row.Children.Add(sizeTx);

            var body = new StackPanel();
            body.Children.Add(Text(Loc.T(c.NameKey), 14, FontWeights.SemiBold, usable ? "Ink" : "Muted"));
            body.Children.Add(Text(Loc.T(c.DescKey), 12.5, null, "Muted", new Thickness(0, 2, 0, 0)));
            row.Children.Add(body);
            list.Children.Add(row);
            if (i < cleanCats.Count - 1) list.Children.Add(new Border { Height = 1, Background = Theme.Br("Line") });
        }
        ResultsPanel.Children.Add(Card(list));

        long sel = cleanCats.Where(c => CleanUsable(c) && !cleanOff.Contains(c.Id) && cleanSizes.ContainsKey(c.Id)).Sum(c => cleanSizes[c.Id].Bytes);
        var bar = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        var go = new Button { Style = (Style)FindResource("Primary"), IsEnabled = cleanScanned && !cleanBusy && sel > 0, Content = Loc.T("cl.clean_btn", DiskCleanup.FormatSize(sel)) };
        go.Click += (_, _) => CleanNow();
        var again = new Button { Style = (Style)FindResource("Btn"), IsEnabled = !cleanBusy, Content = Loc.T("cl.analyze") };
        again.Click += async (_, _) => await ScanCleanAsync();
        bar.Children.Add(go); bar.Children.Add(again);
        ResultsPanel.Children.Add(bar);
        if (cleanBusy) ResultsPanel.Children.Add(Text(Loc.T("cl.working"), 12.5, null, "Muted", new Thickness(2, 0, 0, 0)));
        if (cleanFreed is long f) ResultsPanel.Children.Add(Text(Loc.T("cl.done", DiskCleanup.FormatSize(f)), 14, FontWeights.SemiBold, "Ok", new Thickness(2, 4, 0, 0)));
        if (cleanFreed != null && cleanLog is string lg && File.Exists(lg))
        {
            var open = new Button { Style = (Style)FindResource("Btn"), Content = Loc.T("cl.log_btn"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            open.Click += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(lg) { UseShellExecute = true }); } catch { } };
            ResultsPanel.Children.Add(open);
        }
        if (!Scanner.IsAdmin) ResultsPanel.Children.Add(Text(Loc.T("cl.admin_hint"), 12.5, null, "Muted", new Thickness(2, 10, 0, 0)));
    }

    // ---------------------------------------------------------------- driver updates
    List<DriverUpdate> drivers = new();
    readonly HashSet<string> driverOff = new();
    bool driverBusy, driverSearched;
    string? driverError, driverMsg;

    async Task SearchDriversAsync()
    {
        driverBusy = true; driverError = null; driverMsg = null; Render();
        var (list, err) = await Task.Run(DriverUpdates.Search);
        drivers = list; driverError = err; driverSearched = true; driverBusy = false;
        if (toolView == "drivers") Render();
    }

    async void InstallDrivers()
    {
        if (!Scanner.IsAdmin) { MessageBox.Show(this, Loc.T("dr.need_admin"), Loc.T("ui.drivers"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var chosen = drivers.Where(d => !driverOff.Contains(d.Title)).ToList();
        if (chosen.Count == 0) return;
        var ask = MessageBox.Show(this, Loc.T("dr.confirm_body", string.Join("\n", chosen.Select(d => "• " + d.Title))),
            Loc.T("dr.confirm_title"), MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ask != MessageBoxResult.Yes) return;
        driverBusy = true; driverMsg = null; Render();
        var r = await Task.Run(() => DriverUpdates.Install(chosen));
        driverBusy = false;
        driverMsg = r.Error != null ? Loc.T("dr.err", r.Error) : Loc.T("dr.done", r.Installed, r.Failed) + (r.RebootRequired ? " " + Loc.T("dr.reboot") : "");
        await SearchDriversAsync();
    }

    void RenderDrivers()
    {
        ResultsPanel.Children.Add(Text(Loc.T("dr.title"), 18, FontWeights.Bold, "Ink", new Thickness(2, 0, 0, 4)));
        ResultsPanel.Children.Add(Text(Loc.T("dr.intro"), 13, null, "Muted", new Thickness(2, 0, 0, 12)));

        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var search = new Button { Style = (Style)FindResource(driverSearched ? "Btn" : "Primary"), IsEnabled = !driverBusy, Content = Loc.T("dr.search") };
        search.Click += async (_, _) => await SearchDriversAsync();
        bar.Children.Add(search);
        int n = drivers.Count(d => !driverOff.Contains(d.Title));
        if (driverSearched && drivers.Count > 0)
        {
            var inst = new Button { Style = (Style)FindResource("Primary"), IsEnabled = !driverBusy && n > 0, Content = Loc.T("dr.install", n) };
            inst.Click += (_, _) => InstallDrivers();
            bar.Children.Add(inst);
        }
        ResultsPanel.Children.Add(bar);
        if (driverBusy) ResultsPanel.Children.Add(Text(Loc.T("dr.working"), 12.5, null, "Muted", new Thickness(2, 0, 0, 8)));

        if (driverError != null) ResultsPanel.Children.Add(Text(Loc.T("dr.err", driverError), 13, null, "Bad", new Thickness(2, 0, 0, 8)));
        else if (driverSearched && drivers.Count == 0 && !driverBusy)
            ResultsPanel.Children.Add(Card(new TextBlock { Text = "✓  " + Loc.T("dr.none"), Foreground = Theme.Br("Ok"), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(18, 14, 18, 14) }));
        else if (drivers.Count > 0)
        {
            var list = new StackPanel();
            for (int i = 0; i < drivers.Count; i++)
            {
                var d = drivers[i];
                var row = new DockPanel { Margin = new Thickness(16, 11, 16, 11) };
                var box = new CheckBox { IsChecked = !driverOff.Contains(d.Title), IsEnabled = !driverBusy, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
                var title = d.Title;
                box.Checked += (_, _) => { driverOff.Remove(title); Render(); };
                box.Unchecked += (_, _) => { driverOff.Add(title); Render(); };
                DockPanel.SetDock(box, Dock.Left); row.Children.Add(box);
                var body = new StackPanel();
                body.Children.Add(Text(d.Title, 13.5, FontWeights.SemiBold));
                string meta = string.Join("  ·  ", new[] { d.Manufacturer, d.Class, d.Date?.ToString("d") ?? "", d.SizeBytes > 0 ? DiskCleanup.FormatSize(d.SizeBytes) : "" }.Where(s => s.Length > 0));
                if (meta.Length > 0) body.Children.Add(Text(meta, 12.5, null, "Muted", new Thickness(0, 2, 0, 0)));
                row.Children.Add(body);
                list.Children.Add(row);
                if (i < drivers.Count - 1) list.Children.Add(new Border { Height = 1, Background = Theme.Br("Line") });
            }
            ResultsPanel.Children.Add(Card(list));
        }
        if (driverMsg != null) ResultsPanel.Children.Add(Text(driverMsg, 14, FontWeights.SemiBold, "Ok", new Thickness(2, 10, 0, 0)));
        ResultsPanel.Children.Add(Text(Loc.T(Scanner.IsAdmin ? "dr.note" : "dr.note_admin"), 12.5, null, "Muted", new Thickness(2, 12, 0, 0)));
    }
}
