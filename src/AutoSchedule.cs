using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace PulseCheck;

/// <summary>
/// Creates and removes the two Windows scheduled tasks that start the automatic check: 3 minutes after the user signs in
/// (at most once a day) and every Sunday at 18:00 (caught up if the PC was off). They belong to the current user, run
/// without administrator rights and are visible in the Windows Task Scheduler.
/// </summary>
/// <summary>How often the automatic check runs.</summary>
public enum AutoFreq { Startup, Daily, Weekly }

public static class AutoSchedule
{
    public const string StartupTask = "PulseCheck Startup Check";
    public const string WeeklyTask = "PulseCheck Weekly Check";

    /// <summary>What the task launches. In the Store package that is the app execution alias (the package folder itself is not launchable).</summary>
    public static string ExePath()
    {
        if (PackageInfo.IsPackaged)
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "pulsecheck.exe");
        return Environment.ProcessPath ?? "PulseCheck.exe";
    }

    public static string BuildXml(bool weekly, string exe, string user, bool daily = true)
    {
        string trigger = weekly
            ? @"<CalendarTrigger><StartBoundary>2026-01-04T18:00:00</StartBoundary><Enabled>true</Enabled><ScheduleByWeek><DaysOfWeek><Sunday /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger>"
            : $"<LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId><Delay>PT3M</Delay></LogonTrigger>";
        string args = weekly || !daily ? AutoCheck.Flag : AutoCheck.Flag + " " + AutoCheck.DailyFlag;
        string desc = weekly ? "PulseCheck: weekly PC health check (read-only, report + notification)." : (daily ? "PulseCheck: PC health check after sign-in, at most once a day (read-only, report + notification)." : "PulseCheck: PC health check after every sign-in (read-only, report + notification).");
        return $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Author>PulseCheck</Author><Description>{SecurityElement.Escape(desc)}</Description></RegistrationInfo>
  <Triggers>{trigger}</Triggers>
  <Principals><Principal id=""Author""><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>{(weekly ? "true" : "false")}</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <ExecutionTimeLimit>PT30M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author""><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{args}</Arguments></Exec></Actions>
</Task>";
    }

    static (int code, string output) Schtasks(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.Default, StandardErrorEncoding = Encoding.Default,
            };
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } return (-1, "timeout"); }
            return (p.ExitCode, (o.Result + " " + e.Result).Trim());
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }

    /// <summary>The frequency currently installed, or null when the automatic check is off.</summary>
    public static AutoFreq? Current()
    {
        var (code, xml) = Schtasks($"/Query /TN \"{StartupTask}\" /XML");
        if (code == 0) return xml.Contains(AutoCheck.DailyFlag) ? AutoFreq.Daily : AutoFreq.Startup;
        return Schtasks($"/Query /TN \"{WeeklyTask}\"").code == 0 ? AutoFreq.Weekly : null;
    }

    public static bool IsEnabled() => Current() != null;

    /// <summary>True when a task exists but points to another copy of the app (moved or updated): it must be recreated.</summary>
    public static bool NeedsRefresh()
    {
        foreach (var name in new[] { StartupTask, WeeklyTask })
        {
            var (code, xml) = Schtasks($"/Query /TN \"{name}\" /XML");
            if (code != 0) continue;
            var m = System.Text.RegularExpressions.Regex.Match(xml, "<Command>(.*?)</Command>", System.Text.RegularExpressions.RegexOptions.Singleline);
            return m.Success && !string.Equals(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value.Trim()), ExePath(), StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    /// <summary>Installs the tasks of one frequency (and removes the ones it does not use). Returns null on success, or the reason of the failure.</summary>
    public static string? Install(AutoFreq freq, bool removeOnFailure = true)
    {
        string user = WindowsIdentity.GetCurrent().Name, exe = ExePath();
        var plan = freq switch
        {
            AutoFreq.Startup => new[] { (weekly: false, daily: false, name: StartupTask) },
            AutoFreq.Daily => new[] { (weekly: false, daily: true, name: StartupTask), (weekly: true, daily: true, name: WeeklyTask) },
            _ => new[] { (weekly: true, daily: true, name: WeeklyTask) },
        };
        foreach (var (weekly, daily, name) in plan)
        {
            var tmp = Path.Combine(Path.GetTempPath(), $"pulsecheck-task-{Guid.NewGuid():N}.xml");
            try
            {
                File.WriteAllText(tmp, BuildXml(weekly, exe, user, daily), Encoding.Unicode);
                var (code, o) = Schtasks($"/Create /TN \"{name}\" /XML \"{tmp}\" /F");
                if (code != 0) { if (removeOnFailure) Remove(); return o; }
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
        foreach (var unused in new[] { StartupTask, WeeklyTask }.Where(n => !plan.Any(p => p.name == n)))
            Schtasks($"/Delete /TN \"{unused}\" /F");
        return null;
    }
    public static void Remove()
    {
        Schtasks($"/Delete /TN \"{StartupTask}\" /F");
        Schtasks($"/Delete /TN \"{WeeklyTask}\" /F");
    }
}
