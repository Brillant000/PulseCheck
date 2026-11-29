using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace PulseCheck;

/// <summary>Trial and subscription screens. Does nothing while <see cref="Licensing.Enabled"/> is false.</summary>
public partial class MainWindow
{
    LicenseState license = LicenseState.Allowed;

    async Task RefreshLicense()
    {
        license = await Licensing.StateAsync();
        Render();
    }

    /// <summary>
    /// Only the Improvements and Speedtest tabs are premium. The diagnostic, fixes, cleanup, drivers, automatic check,
    /// reports and settings stay free, so a locked licence never hides anything but those two.
    /// </summary>
    bool PremiumLocked => license == LicenseState.Locked;

    UIElement PaywallCard()
    {
        bool store = PackageInfo.IsPackaged;
        var sp = new StackPanel { Margin = new Thickness(28, 26, 28, 26), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 640 };
        var title = Text(Loc.T(store ? "lic.start_title" : "lic.locked_title"), 22, FontWeights.Bold); title.TextAlignment = TextAlignment.Center;
        var desc = Text(Loc.T("lic.desc"), 14, null, "Muted", new Thickness(0, 10, 0, 18)); desc.TextAlignment = TextAlignment.Center;
        sp.Children.Add(title); sp.Children.Add(desc);

        var go = new Button { Content = Loc.T(store ? "lic.btn_start" : "lic.btn_store"), Style = (Style)FindResource("Primary"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
        go.Click += async (_, _) =>
        {
            if (!store)
            {
                try { Process.Start(new ProcessStartInfo($"ms-windows-store://pdp/?productid={Licensing.StoreProductId}") { UseShellExecute = true }); } catch { }
                return;
            }
            var err = await StoreLicense.PurchaseAsync(Licensing.AddOnToken, new WindowInteropHelper(this).Handle);
            if (err == null) await RefreshLicense();
            else MessageBox.Show(this, Loc.T("lic.err", err), Loc.T("lic.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        sp.Children.Add(go);
        return Card(sp);
    }

    /// <summary>The "Subscription" card of the Settings tab (only when the paywall is on).</summary>
    UIElement SubscriptionCard()
    {
        var st = AppSettings.Current;
        string line = license switch
        {
            LicenseState.Subscribed => Loc.T("lic.status_sub"),
            LicenseState.Locked => Loc.T("lic.status_locked"),
            _ => PackageInfo.IsPackaged ? Loc.T("lic.status_unknown") : Loc.T("lic.status_trial", Licensing.TrialDaysLeft(st)),
        };
        var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
        sp.Children.Add(Text(Loc.T("lic.title"), 14.5, FontWeights.SemiBold));
        sp.Children.Add(Text(line, 13, null, "Muted", new Thickness(0, 3, 0, 0)));
        if (PackageInfo.IsPackaged)
        {
            var b = new Button { Content = Loc.T("lic.btn_manage"), Style = (Style)FindResource("Btn"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            b.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("https://account.microsoft.com/services") { UseShellExecute = true }); } catch { } };
            sp.Children.Add(b);
        }
        return Card(sp);
    }
}