using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PulseCheck;
using Xunit;

namespace PulseCheck.Tests;

public class AutoCheckTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "pulsecheck-auto-" + Guid.NewGuid().ToString("N"));
    readonly string oldDir = AutoCheck.Dir;
    public AutoCheckTests() { AutoCheck.Dir = dir; Directory.CreateDirectory(dir); }
    public void Dispose() { AutoCheck.Dir = oldDir; PackageInfo.Override = null; try { Directory.Delete(dir, true); } catch { } }

    void Report(DateTime when, int score) => File.WriteAllText(Path.Combine(dir, $"auto-{when:yyyyMMdd-HHmmss}-{score}.html"), "<html/>");

    [Fact]
    public void Daily_mode_runs_when_there_is_no_report_or_the_last_one_is_24h_old_and_skips_otherwise()
    {
        var now = new DateTime(2026, 11, 28, 12, 0, 0);
        Assert.True(AutoCheck.IsDue(now));                         // no report yet
        Report(now.AddHours(-5), 90);
        Assert.False(AutoCheck.IsDue(now));                        // checked 5 h ago: skip
        Report(now.AddHours(-25), 80);
        Assert.False(AutoCheck.IsDue(now));                        // the newest one counts
        Assert.True(AutoCheck.IsDue(now.AddHours(20)));            // 25 h after the newest: due again
    }

    [Fact]
    public void The_last_report_gives_its_date_and_score_from_the_file_name()
    {
        Report(new DateTime(2026, 11, 1, 8, 0, 0), 70);
        Report(new DateTime(2026, 11, 28, 19, 42, 5), 95);
        File.WriteAllText(Path.Combine(dir, "auto-garbage.html"), "x");           // ignored
        File.WriteAllText(Path.Combine(dir, "other.html"), "x");                   // ignored
        var l = AutoCheck.Last();
        Assert.NotNull(l);
        Assert.Equal(95, l!.Score);
        Assert.Equal(new DateTime(2026, 11, 28, 19, 42, 5), l.When);
    }

    [Fact]
    public void Only_the_20_newest_reports_are_kept()
    {
        var start = new DateTime(2026, 1, 1, 10, 0, 0);
        for (int i = 0; i < 25; i++) Report(start.AddDays(i), 80 + i % 10);
        File.WriteAllText(Path.Combine(dir, "keep-me.html"), "x");                 // not ours: untouched
        AutoCheck.Prune();
        var left = Directory.GetFiles(dir, "auto-*.html");
        Assert.Equal(20, left.Length);
        Assert.DoesNotContain(left, f => f.Contains("20260101-"));                 // oldest gone
        Assert.Contains(left, f => f.Contains("20260125-"));                       // newest kept
        Assert.True(File.Exists(Path.Combine(dir, "keep-me.html")));
    }

    [Fact]
    public void The_startup_task_waits_3_minutes_after_sign_in_runs_once_a_day_and_does_not_stop_on_battery()
    {
        var x = XDocument.Parse(AutoSchedule.BuildXml(false, @"C:\Apps\Pulse & Check\PulseCheck.exe", @"PC\brian"));
        XNamespace n = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Equal("PT3M", (string?)x.Descendants(n + "LogonTrigger").Single().Element(n + "Delay"));
        Assert.Equal(@"PC\brian", (string?)x.Descendants(n + "LogonTrigger").Single().Element(n + "UserId"));
        Assert.Equal("LeastPrivilege", (string?)x.Descendants(n + "RunLevel").Single());
        Assert.Equal("false", (string?)x.Descendants(n + "DisallowStartIfOnBatteries").Single());
        Assert.Equal("false", (string?)x.Descendants(n + "StopIfGoingOnBatteries").Single());
        Assert.Equal("false", (string?)x.Descendants(n + "StartWhenAvailable").Single());
        Assert.Equal(@"C:\Apps\Pulse & Check\PulseCheck.exe", (string?)x.Descendants(n + "Command").Single());
        Assert.Equal("--auto-check --daily", (string?)x.Descendants(n + "Arguments").Single());
    }

    [Fact]
    public void The_every_startup_task_has_no_daily_limit()
    {
        var x = XDocument.Parse(AutoSchedule.BuildXml(false, @"C:\PulseCheck.exe", @"PC\brian", daily: false));
        XNamespace n = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Equal("--auto-check", (string?)x.Descendants(n + "Arguments").Single());
        Assert.Equal("PT3M", (string?)x.Descendants(n + "Delay").Single());
    }

    [Fact]
    public void The_weekly_task_runs_every_sunday_at_18h_and_catches_up_when_the_PC_was_off()
    {
        var x = XDocument.Parse(AutoSchedule.BuildXml(true, @"C:\PulseCheck.exe", @"PC\brian"));
        XNamespace n = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var start = DateTime.Parse((string)x.Descendants(n + "StartBoundary").Single()!);
        Assert.Equal(DayOfWeek.Sunday, start.DayOfWeek);
        Assert.Equal(18, start.Hour);
        Assert.Single(x.Descendants(n + "Sunday"));
        Assert.Equal("1", (string?)x.Descendants(n + "WeeksInterval").Single());
        Assert.Equal("true", (string?)x.Descendants(n + "StartWhenAvailable").Single());
        Assert.Equal("--auto-check", (string?)x.Descendants(n + "Arguments").Single());     // every week, even if checked today
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Windows_Task_Scheduler_accepts_both_task_definitions_without_registering_anything(bool weekly)
    {
        var t = Type.GetTypeFromProgID("Schedule.Service");
        if (t == null) return;                                         // not Windows: nothing to validate
        dynamic svc = Activator.CreateInstance(t)!;
        svc.Connect();
        dynamic def = svc.NewTask(0);
        def.XmlText = AutoSchedule.BuildXml(weekly, @"C:\PulseCheck.exe", System.Security.Principal.WindowsIdentity.GetCurrent().Name);
        Assert.Equal(weekly ? 1 : 1, (int)def.Triggers.Count);          // parsed: one trigger
        Assert.Equal("--auto-check" + (weekly ? "" : " --daily"), (string)def.Actions[1].Arguments);
    }

    [Fact]
    public void In_the_Store_package_the_task_starts_the_app_through_its_execution_alias()
    {
        PackageInfo.Override = true;
        var p = AutoSchedule.ExePath();
        Assert.EndsWith(@"Microsoft\WindowsApps\pulsecheck.exe", p, StringComparison.OrdinalIgnoreCase);
        PackageInfo.Override = false;
        Assert.DoesNotContain(@"WindowsApps\pulsecheck.exe", AutoSchedule.ExePath(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_Store_manifest_declares_the_pulsecheck_exe_alias()
    {
        var root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "packaging", "msix", "AppxManifest.xml"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var m = File.ReadAllText(Path.Combine(root!, "packaging", "msix", "AppxManifest.xml"));
        Assert.Contains("windows.appExecutionAlias", m);
        Assert.Contains("Alias=\"pulsecheck.exe\"", m);
    }

    [Theory] [InlineData("en")] [InlineData("fr")] [InlineData("es")] [InlineData("de")]
    public void Every_automatic_check_text_is_translated_with_the_same_placeholders(string code)
    {
        string[] keys = { "ac.title", "ac.new", "ac.on", "ac.desc", "ac.enable", "ac.disable", "ac.off", "ac.none", "ac.last", "ac.open",
                          "ac.folder", "ac.confirm_title", "ac.confirm_body", "ac.failed", "ac.notif_title", "ac.notif_ok", "ac.notif_bad",
                          "ac.setup_intro", "ac.freq_title", "ac.f_startup", "ac.f_startup_d", "ac.f_daily", "ac.f_daily_d", "ac.f_weekly", "ac.f_weekly_d",
                          "ac.rec", "ac.setup_yes", "ac.setup_save", "ac.setup_later", "ac.change", "ac.freq_now", "ac.tab", "ac.recent" };
        foreach (var k in keys)
        {
            Loc.Set("en"); var en = Loc.T(k);
            Loc.Set(code); var s = Loc.T(k);
            Assert.NotEqual(k, s);
            var ph = (string x) => Regex.Matches(x, @"\{\d\}").Select(m => m.Value).OrderBy(v => v).ToArray();
            Assert.Equal(ph(en), ph(s));
            if (code != "en" && k != "ac.notif_title") Assert.NotEqual(en, s);
        }
        Loc.Set("en");
    }
}
