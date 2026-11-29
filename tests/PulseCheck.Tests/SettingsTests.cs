using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using PulseCheck;
using Xunit;

namespace PulseCheck.Tests;

/// <summary>Settings file, startup entry, desktop icon, elevation rule and the "best upgrade" verdict. Nothing here touches the real startup list or the real Desktop.</summary>
public class SettingsTests : IDisposable
{
    readonly string tmp = Path.Combine(Path.GetTempPath(), "pulsecheck-set-" + Guid.NewGuid().ToString("N"));
    readonly string oldSettings = AppSettings.FilePath, oldDesktop = DesktopShortcut.Folder;
    readonly string oldRun = StartupEntry.RunKeyPath, oldApproved = StartupEntry.ApprovedKeyPath;
    readonly string testKey = @"Software\PulseCheckTest\" + Guid.NewGuid().ToString("N");

    public SettingsTests()
    {
        Directory.CreateDirectory(tmp);
        AppSettings.FilePath = Path.Combine(tmp, "settings.json"); AppSettings.Reset();
        DesktopShortcut.Folder = tmp;
        StartupEntry.RunKeyPath = testKey + @"\Run"; StartupEntry.ApprovedKeyPath = testKey + @"\Approved";
        PackageInfo.Override = false;
    }

    public void Dispose()
    {
        AppSettings.FilePath = oldSettings; AppSettings.Reset(); DesktopShortcut.Folder = oldDesktop;
        StartupEntry.RunKeyPath = oldRun; StartupEntry.ApprovedKeyPath = oldApproved; PackageInfo.Override = null;
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\PulseCheckTest", false); } catch { }
        try { Directory.Delete(tmp, true); } catch { }
    }

    [Fact]
    public void Settings_are_saved_and_read_back_and_a_damaged_file_gives_the_defaults()
    {
        var s = AppSettings.Current;
        Assert.False(s.LaunchAtStartup); Assert.False(s.AlwaysAdmin); Assert.Null(s.AutoFreq);
        s.LaunchAtStartup = true; s.AlwaysAdmin = true; s.AutoFreq = AutoFreq.Daily; s.Save();

        AppSettings.Reset();
        var again = AppSettings.Current;
        Assert.True(again.LaunchAtStartup); Assert.True(again.AlwaysAdmin); Assert.Equal(AutoFreq.Daily, again.AutoFreq);

        File.WriteAllText(AppSettings.FilePath, "{ not json");
        AppSettings.Reset();
        Assert.False(AppSettings.Current.LaunchAtStartup);
    }

    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, true)]
    [InlineData(false, "startup", true)]
    [InlineData(false, "daily", true)]
    [InlineData(false, "weekly", false)]
    [InlineData(true, "weekly", true)]
    public void The_startup_entry_is_needed_for_launch_at_startup_or_a_startup_or_daily_check(bool launch, string? auto, bool needed)
    {
        var s = new AppSettings { LaunchAtStartup = launch, AutoCheck = auto };
        Assert.Equal(needed, AutoSchedule.StartupNeeded(s));
    }

    [Fact]
    public void The_startup_entry_is_a_named_Run_value_that_task_manager_lists_and_it_can_be_removed()
    {
        Assert.False(StartupEntry.IsOn());
        Assert.Null(StartupEntry.Set(true, @"C:\Apps\PulseCheck\PulseCheck.exe"));
        Assert.True(StartupEntry.IsOn());
        Assert.Equal("\"C:\\Apps\\PulseCheck\\PulseCheck.exe\" --startup", StartupEntry.StoredCommand());
        using (var k = Registry.CurrentUser.OpenSubKey(StartupEntry.RunKeyPath)) Assert.Contains("PulseCheck", k!.GetValueNames());   // the name shown in Startup apps
        Assert.Null(StartupEntry.Set(false));
        Assert.False(StartupEntry.IsOn());
        Assert.Null(StartupEntry.Set(false));                           // turning it off twice is harmless
    }

    [Fact]
    public void Turning_the_startup_entry_on_clears_a_disabled_mark_left_by_task_manager()
    {
        using (var a = Registry.CurrentUser.CreateSubKey(StartupEntry.ApprovedKeyPath)) a.SetValue(StartupEntry.Name, new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        Assert.Null(StartupEntry.Set(true, @"C:\x\PulseCheck.exe"));
        using var k = Registry.CurrentUser.OpenSubKey(StartupEntry.ApprovedKeyPath);
        Assert.Null(k!.GetValue(StartupEntry.Name));
    }

    [Fact]
    public void The_desktop_icon_is_created_pointing_to_the_app_and_removed_cleanly()
    {
        Assert.False(DesktopShortcut.Exists());
        Assert.Null(DesktopShortcut.Set(true, @"C:\Windows\System32\notepad.exe"));
        Assert.True(DesktopShortcut.Exists());
        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic lnk = sh.CreateShortcut(DesktopShortcut.LinkPath);
        Assert.Equal(@"C:\Windows\System32\notepad.exe", (string)lnk.TargetPath);
        Assert.Null(DesktopShortcut.Set(false));
        Assert.False(DesktopShortcut.Exists());
        Assert.Null(DesktopShortcut.Set(false));                        // removing it twice is harmless
    }

    [Theory]
    [InlineData(true, false, new string[0], false, true)]                // wanted, not admin, manual launch: relaunch elevated
    [InlineData(false, false, new string[0], false, false)]              // not wanted
    [InlineData(true, true, new string[0], false, false)]                // already admin
    [InlineData(true, false, new[] { "--elevated" }, false, false)]      // the elevated copy never relaunches again
    [InlineData(true, false, new[] { "--auto-check" }, false, false)]    // background modes stay quiet
    [InlineData(true, false, new[] { "--screenshot", "a.png" }, false, false)]
    [InlineData(true, false, new string[0], true, false)]                // opened by Windows at sign-in: no prompt at boot
    public void Always_administrator_applies_only_to_a_manual_launch_that_is_not_already_elevated(bool wanted, bool isAdmin, string[] args, bool atLogon, bool expected)
        => Assert.Equal(expected, App.ShouldElevate(args, new AppSettings { AlwaysAdmin = wanted }, isAdmin, atLogon));

    // ---------------------------------------------------------------- Solutions: the best upgrade
    static HardwareInfo Balanced() => new()
    {
        CpuName = "AMD Ryzen 5 7500F", CpuTier = 7, Cores = 6, Socket = "AM5",
        GpuName = "NVIDIA GeForce RTX 5060 Ti", GpuTier = 6, GpuVendor = "nvidia", VramGB = 16,
        ScreenW = 1920, ScreenH = 1080, ScreenHz = 165, ScreenMaxHz = 165,
        RamGB = 32, RamModules = 2, RamSlots = 4, RamType = "DDR5", RamSpeed = 6000,
        HasSsd = true, SysFreePct = 50, SysFreeGB = 900, UptimeDays = 1,
    };

    [Fact]
    public void A_balanced_gaming_pc_has_no_best_upgrade()
        => Assert.Null(Advisor.Best(Advisor.Build(Balanced(), Usage.Gaming)));

    [Fact]
    public void A_weak_graphics_card_on_a_fast_screen_is_the_best_gaming_upgrade()
    {
        var h = Balanced(); h.GpuName = "NVIDIA GeForce GTX 1060"; h.GpuTier = 3; h.ScreenW = 2560; h.ScreenH = 1440; h.ScreenHz = 144; h.ScreenMaxHz = 144;
        var best = Advisor.Best(Advisor.Build(h, Usage.Gaming));
        Assert.NotNull(best);
        Assert.Equal(Part.Gpu, Advisor.PartOf(best!));
    }

    [Fact]
    public void Too_little_memory_is_the_best_upgrade_for_work_and_video_editing_even_with_a_good_graphics_card()
    {
        var h = Balanced(); h.RamGB = 8; h.RamModules = 1;
        var best = Advisor.Best(Advisor.Build(h, Usage.Creator));
        Assert.NotNull(best);
        Assert.Equal(Part.Memory, Advisor.PartOf(best!));
    }

    [Fact]
    public void A_hard_disk_only_pc_gets_storage_as_the_best_upgrade()
    {
        var h = Balanced(); h.HasSsd = false; h.HasHdd = true;
        var best = Advisor.Best(Advisor.Build(h, Usage.Work));
        Assert.NotNull(best);
        Assert.Equal(Part.Storage, Advisor.PartOf(best!));
    }

    [Fact]
    public void The_best_upgrade_is_the_one_with_the_lowest_priority_number_then_the_lowest_cost()
    {
        var h = Balanced(); h.HasSsd = false; h.HasHdd = true; h.RamGB = 8; h.RamModules = 1;
        var all = Advisor.Build(h, Usage.Work);
        var best = Advisor.Best(all)!;
        foreach (var other in all.Where(s => s.Kind == SugKind.Upgrade && Advisor.PartOf(s) != null))
            Assert.True(best.Priority < other.Priority || (best.Priority == other.Priority && best.Cost <= other.Cost));
    }
}
