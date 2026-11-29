using System;
using System.IO;
using PulseCheck;
using Xunit;

namespace PulseCheck.Tests;

/// <summary>Trial and subscription rules. They run with a throw-away settings file and a fake clock.</summary>
public class LicensingTests : IDisposable
{
    readonly string tmp = Path.Combine(Path.GetTempPath(), "pulsecheck-lic-" + Guid.NewGuid().ToString("N"));
    readonly string oldSettings = AppSettings.FilePath;
    DateTime now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    public LicensingTests()
    {
        Directory.CreateDirectory(tmp);
        AppSettings.FilePath = Path.Combine(tmp, "settings.json"); AppSettings.Reset();
        Licensing.Now = () => now; Licensing.EnabledOverride = true; PackageInfo.Override = false;
    }

    public void Dispose()
    {
        AppSettings.FilePath = oldSettings; AppSettings.Reset();
        Licensing.Now = () => DateTime.UtcNow; Licensing.EnabledOverride = null; PackageInfo.Override = null;
        try { Directory.Delete(tmp, true); } catch { }
    }

    [Fact]
    public void The_paywall_is_off_until_a_real_subscription_is_configured()
    {
        Licensing.EnabledOverride = null;
        Assert.Equal("", Licensing.AddOnToken);                       // not configured in this build
        Assert.False(Licensing.Enabled);
        Assert.Equal(LicenseState.Allowed, Licensing.LocalState(AppSettings.Current));
        Assert.Equal(LicenseState.Allowed, Licensing.StateAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void A_regular_exe_is_free_for_30_days_from_its_first_launch_then_locked()
    {
        var s = AppSettings.Current;
        Assert.Equal(LicenseState.Trial, Licensing.LocalState(s));    // first launch starts the clock
        Assert.Equal(now, s.TrialStartUtc);
        Assert.Equal(30, Licensing.TrialDaysLeft(s));

        now = now.AddDays(29.5);
        Assert.Equal(LicenseState.Trial, Licensing.LocalState(s));
        Assert.Equal(1, Licensing.TrialDaysLeft(s));

        now = now.AddDays(1);
        Assert.Equal(LicenseState.Locked, Licensing.LocalState(s));
        Assert.Equal(0, Licensing.TrialDaysLeft(s));
    }

    [Fact]
    public void The_trial_start_is_remembered_between_launches()
    {
        Licensing.LocalState(AppSettings.Current);
        now = now.AddDays(10);
        AppSettings.Reset();                                           // a new launch reads the file again
        Assert.Equal(20, Licensing.TrialDaysLeft(AppSettings.Current));
    }

    [Theory]
    [InlineData(true, LicenseState.Subscribed)]
    [InlineData(false, LicenseState.Locked)]
    [InlineData(null, LicenseState.Allowed)]                          // the Store cannot be reached: never lock a user out
    public void The_answer_of_the_Store_decides_in_the_Store_package(bool? hasSubscription, LicenseState expected)
        => Assert.Equal(expected, Licensing.FromStore(hasSubscription));

    [Fact]
    public void Only_the_Improvements_and_Speedtest_tabs_depend_on_the_licence()
    {
        // the licence only ever lists what is locked in MainWindow.PremiumLocked: the free parts never read it
        var src = File.ReadAllText(Path.Combine(FindRoot(), "src", "MainWindow.xaml.cs"));
        Assert.Contains("PremiumLocked && (solutions || speedView)", src);
        Assert.DoesNotContain("license == LicenseState.Locked", src);
        Assert.DoesNotContain("Licensing.StateAsync", File.ReadAllText(Path.Combine(FindRoot(), "src", "AutoCheck.cs")));
    }

    static string FindRoot()
    {
        var d = AppContext.BaseDirectory;
        while (d != null && !File.Exists(Path.Combine(d, "src", "MainWindow.xaml.cs"))) d = Path.GetDirectoryName(d);
        return d!;
    }
}