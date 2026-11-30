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

    DateTime? speedPrefilled;

    void RenderSpeed()
    {
        // opening the tab shows the last test instead of empty dashes
        if (sDown == null && !speedRunning && SpeedHistory.Load() is { Count: > 0 } saved)
        {
            var h = saved[0];
            sPing = h.PingMs; sJit = h.JitterMs; sDown = h.DownMbps; sUp = h.UpMbps; speedServer = h.Server; speedPhase = SpeedPhase.Done; speedPrefilled = h.When;
        }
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

        if (sDown is double d && sUp is double u && sPing is double p && sJit is double j && !speedRunning) AddSpeedAnalysis(d, u, p, j);
        AddSpeedHistory();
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
        if (noteTx != null) noteTx.Text = speedError != null ? Loc.T("sp.err", speedError) : speedCancelled ? Loc.T("sp.cancelled")
            : speedPrefilled is DateTime at && !speedRunning ? Loc.T("sp.last_at", at.ToString("g")) : "";
    }

    async void SpeedClick() => await RunSpeedAsync();

    async Task RunSpeedAsync()
    {
        if (speedRunning) { speedCts?.Cancel(); return; }
        speedRunning = true; speedCancelled = false; speedError = null; speedPrefilled = null;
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