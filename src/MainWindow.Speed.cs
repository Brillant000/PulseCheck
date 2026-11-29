using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace PulseCheck;

/// <summary>The Speedtest tab: latency, jitter, download and upload speed, what the connection allows, and the last tests.</summary>
public partial class MainWindow
{
    bool speedView;
    RadioButton? viewSpeed;
    CancellationTokenSource? speedCts;
    bool speedRunning;
    SpeedPhase speedPhase;
    double speedLive;
    double? sPing, sJit, sDown, sUp;
    string? speedServer, speedError;
    bool speedCancelled;
    SpeedGauge? gauge;
    TextBlock? pingTx, jitTx, downTx, upTx, serverTx, noteTx;
    Button? speedBtn;

    Border Metric(string labelKey, string unit, out TextBlock value)
    {
        value = new TextBlock { Text = "–", FontSize = 24, FontWeight = FontWeights.Bold, Foreground = Theme.Br("Ink"), HorizontalAlignment = HorizontalAlignment.Center };
        var sp = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        sp.Children.Add(Text(Loc.T(labelKey), 12.5, null, "Muted")); ((TextBlock)sp.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(value);
        var u = Text(unit, 12, null, "Muted"); u.HorizontalAlignment = HorizontalAlignment.Center; sp.Children.Add(u);
        return new Border { Background = Theme.Br("Soft"), BorderBrush = Theme.Br("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Margin = new Thickness(5), Child = sp };
    }

    void RenderSpeed()
    {
        ResultsPanel.Children.Add(Text(Loc.T("sp.title"), 18, FontWeights.Bold, "Ink", new Thickness(2, 0, 0, 10)));

        var hero = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        gauge = new SpeedGauge { Width = 260, Height = 250, HorizontalAlignment = HorizontalAlignment.Center };
        hero.Children.Add(gauge);

        speedBtn = new Button { Style = (Style)FindResource("Primary"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10), MinWidth = 180 };
        speedBtn.Click += (_, _) => SpeedClick();
        hero.Children.Add(speedBtn);
        noteTx = Text("", 12.5, null, "Muted"); noteTx.TextAlignment = TextAlignment.Center; noteTx.HorizontalAlignment = HorizontalAlignment.Center;
        hero.Children.Add(noteTx);

        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 14, 0, 0) };
        grid.Children.Add(Metric("sp.ping", "ms", out pingTx));
        grid.Children.Add(Metric("sp.jitter", "ms", out jitTx));
        grid.Children.Add(Metric("sp.down", "Mb/s", out downTx));
        grid.Children.Add(Metric("sp.up", "Mb/s", out upTx));
        hero.Children.Add(grid);
        serverTx = Text("", 12, null, "Muted", new Thickness(0, 6, 0, 0)); serverTx.TextAlignment = TextAlignment.Center; serverTx.HorizontalAlignment = HorizontalAlignment.Center;
        hero.Children.Add(serverTx);
        var heroCard = Card(hero); heroCard.CornerRadius = new CornerRadius(16);
        ResultsPanel.Children.Add(heroCard);

        if (sDown is double d && sUp is double u && sPing is double p && sJit is double j && !speedRunning)
        {
            ResultsPanel.Children.Add(Text(Loc.T("sp.uses"), 15, FontWeights.SemiBold, "Ink", new Thickness(2, 8, 0, 8)));
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var (key, ok) in new[] { ("sp.use_hd", d >= 5), ("sp.use_4k", d >= 25), ("sp.use_call", d >= 3 && u >= 3), ("sp.use_game", p <= 60 && j <= 30) })
            {
                var chip = new Border
                {
                    Background = Theme.Br("Soft"), BorderBrush = Theme.Br(ok ? "Ok" : "Bad"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 8),
                    Child = Text((ok ? "✓  " : "✕  ") + Loc.T(key), 13, FontWeights.SemiBold, ok ? "Ok" : "Bad"),
                };
                wrap.Children.Add(chip);
            }
            ResultsPanel.Children.Add(wrap);
        }

        var history = SpeedHistory.Load();
        if (history.Count > 0)
        {
            ResultsPanel.Children.Add(Text(Loc.T("sp.history"), 15, FontWeights.SemiBold, "Ink", new Thickness(2, 4, 0, 8)));
            var list = new StackPanel();
            for (int i = 0; i < Math.Min(5, history.Count); i++)
            {
                var h = history[i];
                var row = new Grid { Margin = new Thickness(16, 10, 16, 10) };
                foreach (var w in new[] { 190.0, 130, 130, 110 }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                void Cell(int col, string text, string color = "Ink") { var t = Text(text, 13.5, col == 0 ? FontWeights.Normal : FontWeights.SemiBold, color); Grid.SetColumn(t, col); row.Children.Add(t); }
                Cell(0, h.When.ToString("g"), "Muted"); Cell(1, "▼ " + h.DownMbps.ToString("0.0") + " Mb/s"); Cell(2, "▲ " + h.UpMbps.ToString("0.0") + " Mb/s"); Cell(3, h.PingMs.ToString("0") + " ms"); Cell(4, h.Server, "Muted");
                list.Children.Add(new Border { BorderBrush = Theme.Br("Line"), BorderThickness = new Thickness(0, 0, 0, i == Math.Min(5, history.Count) - 1 ? 0 : 1), Child = row });
            }
            ResultsPanel.Children.Add(Card(list));
        }
        ResultsPanel.Children.Add(Text(Loc.T("sp.privacy"), 11.5, null, "Muted", new Thickness(2, 4, 0, 10)));
        UpdateSpeedUi();
    }

    void UpdateSpeedUi()
    {
        if (gauge == null || speedBtn == null) return;
        string caption = speedPhase switch
        {
            SpeedPhase.Ping => Loc.T("sp.phase_ping"), SpeedPhase.Download => Loc.T("sp.phase_down"), SpeedPhase.Upload => Loc.T("sp.phase_up"),
            SpeedPhase.Done => Loc.T("sp.done"), _ => "",
        };
        double shown = speedPhase is SpeedPhase.Download or SpeedPhase.Upload ? speedLive : speedPhase == SpeedPhase.Done ? sDown ?? 0 : 0;
        gauge.Set(shown, caption, speedPhase == SpeedPhase.Upload ? "Ok" : "Accent");
        speedBtn.Content = Loc.T(speedRunning ? "sp.cancel" : sDown != null ? "sp.again" : "sp.start");
        if (pingTx != null) pingTx.Text = sPing is double p ? p.ToString("0") : "–";
        if (jitTx != null) jitTx.Text = sJit is double j ? j.ToString("0.0") : "–";
        if (downTx != null) downTx.Text = sDown is double d ? d.ToString("0.0") : "–";
        if (upTx != null) upTx.Text = sUp is double u ? u.ToString("0.0") : "–";
        if (serverTx != null) serverTx.Text = speedServer == null ? "" : Loc.T("sp.server", speedServer);
        if (noteTx != null) noteTx.Text = speedError != null ? Loc.T("sp.err", speedError) : speedCancelled ? Loc.T("sp.cancelled") : "";
    }

    async void SpeedClick() => await RunSpeedAsync();

    async Task RunSpeedAsync()
    {
        if (speedRunning) { speedCts?.Cancel(); return; }
        speedRunning = true; speedCancelled = false; speedError = null;
        sPing = sJit = sDown = sUp = null; speedServer = null; speedLive = 0; speedPhase = SpeedPhase.Ping;
        speedCts = new CancellationTokenSource();
        UpdateSpeedUi();
        var progress = new Progress<SpeedUpdate>(u =>
        {
            speedPhase = u.Phase; speedLive = u.Mbps;
            if (u.Phase == SpeedPhase.Download && u.Fraction >= 1) sDown = u.Mbps;
            if (u.Phase == SpeedPhase.Upload && u.Fraction >= 1) sUp = u.Mbps;
            UpdateSpeedUi();
        });
        try
        {
            using var test = new SpeedTest();
            var r = await test.RunAsync(progress, speedCts.Token);
            sPing = r.PingMs; sJit = r.JitterMs; sDown = r.DownMbps; sUp = r.UpMbps; speedServer = r.Server; speedPhase = SpeedPhase.Done;
            SpeedHistory.Add(r);
        }
        catch (OperationCanceledException) { speedPhase = SpeedPhase.Idle; speedCancelled = true; }
        catch (Exception e) { speedPhase = SpeedPhase.Idle; speedError = e.Message; CrashLog.Write(e, "speedtest"); }
        finally { speedRunning = false; }
        if (speedView) Render();       // adds "what your connection allows" and the history
    }
}