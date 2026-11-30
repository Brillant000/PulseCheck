using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PulseCheck;

/// <summary>The Settings tab: launch at startup, always administrator, desktop icon, theme, reports folder.</summary>
public partial class MainWindow
{
    bool settingsView;

    /// <summary>One row: title, explanation, and a switch. <paramref name="apply"/> returns null on success or a reason.</summary>
    Border SwitchRow(string key, bool on, Func<bool, string?> apply, bool last)
    {
        var sw = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        AutomationProperties.SetName(sw, Loc.T(key + ".title"));
        sw.Click += (_, _) =>
        {
            bool want = sw.IsChecked == true;
            string? err = apply(want);
            if (err == null) return;
            sw.IsChecked = !want;
            string msg = err.StartsWith("disabled:") ? Loc.T("st.disabled_user") : Loc.T("st.failed", err);
            MessageBox.Show(this, msg, Loc.T("ui.settings"), MessageBoxButton.OK, MessageBoxImage.Warning);
        };

        var text = new StackPanel();
        text.Children.Add(Text(Loc.T(key + ".title"), 14.5, FontWeights.SemiBold));
        text.Children.Add(Text(Loc.T(key + ".desc"), 12.5, null, "Muted", new Thickness(0, 3, 0, 0)));
        var row = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };
        DockPanel.SetDock(sw, Dock.Right);
        row.Children.Add(sw); row.Children.Add(text);
        return new Border { BorderBrush = Theme.Br("Line"), BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1), Child = row };
    }

    void RenderSettings()
    {
        var st = AppSettings.Current;
        ResultsPanel.Children.Add(Text(Loc.T("st.title"), 18, FontWeights.Bold, "Ink", new Thickness(2, 0, 0, 10)));

        var list = new StackPanel();
        list.Children.Add(SwitchRow("st.startup", st.LaunchAtStartup, want =>
        {
            bool before = st.LaunchAtStartup;
            st.LaunchAtStartup = want; st.Save();
            var err = AutoSchedule.SyncStartup();
            if (err != null) { st.LaunchAtStartup = before; st.Save(); }
            return err;
        }, false));
        list.Children.Add(SwitchRow("st.admin", st.AlwaysAdmin, want => { st.AlwaysAdmin = want; st.Save(); return null; }, false));
        list.Children.Add(SwitchRow("st.desktop", DesktopShortcut.Exists(), want => DesktopShortcut.Set(want), false));
        list.Children.Add(SwitchRow("st.speed", st.IncludeSpeed, want => { st.IncludeSpeed = want; st.Save(); SpeedBox.IsChecked = want; return null; }, false));
        list.Children.Add(SwitchRow("st.theme", Theme.Dark, want => { Theme.Dark = want; Theme.Save(); ApplyTheme(); Render(); return null; }, true));
        ResultsPanel.Children.Add(Card(list));
        if (Licensing.Enabled) ResultsPanel.Children.Add(SubscriptionCard());

        var tools = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var screen = new Button { Content = Loc.T("ui.screentest"), Style = (Style)FindResource("Btn") };
        screen.Click += ScreenTest_Click;
        tools.Children.Add(screen);
        if (Directory.Exists(AutoCheck.Dir))
        {
            var b = new Button { Content = Loc.T("ac.folder"), Style = (Style)FindResource("Btn") };
            b.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(AutoCheck.Dir) { UseShellExecute = true }); } catch { } };
            tools.Children.Add(b);
        }
        ResultsPanel.Children.Add(tools);
    }
}