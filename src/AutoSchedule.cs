using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace PulseCheck;

/// <summary>How often the automatic check runs.</summary>
public enum AutoFreq { Startup, Daily, Weekly }

/// <summary>
/// Sets up the automatic check. The "startup" and "daily" frequencies use the PulseCheck line of Task Manager > Startup
/// (see <see cref="StartupEntry"/>); "daily" and "weekly" also use one Windows scheduled task, every Sunday at 18:00 (caught up
/// if the PC was off). Nothing needs administrator rights, and everything is removed when the check is turned off.
/// </summary>
public static class AutoSchedule
{
    public const string WeeklyTask = "PulseCheck Weekly Check";
    /// <summary>Versions 1.5 and 1.6 started the check from a scheduled task at sign-in; it is removed when found.</summary>
    public const string LegacyLogonTask = "PulseCheck Startup Check";

    /// <summary>What a task or a startup entry launches. In the Store package that is the app execution alias (the package folder itself is not launchable).</summary>
    public static string ExePath()
    {
        if (PackageInfo.IsPackaged)
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "pulsecheck.exe");
        return Environment.ProcessPath ?? "PulseCheck.exe";
    }

    /// <summary>The weekly task: every Sunday at 18:00, caught up if the PC was off.</summary>
    public static string BuildWeeklyXml(string exe, string user)
    {
        return $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Author>PulseCheck</Author><Description>PulseCheck: weekly PC health check (read-only, report + notification).</Description></RegistrationInfo>
  <Triggers><CalendarTrigger><StartBoundary>2026-01-04T18:00:00</StartBoundary><Enabled>true</Enabled><ScheduleByWeek><DaysOfWeek><Sunday /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <ExecutionTimeLimit>PT30M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author""><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{AutoCheck.Flag}</Arguments></Exec></Actions>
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

    /// <summary>The frequency in use, or null when the automatic check is off. The first call also migrates a 1.5 / 1.6 install.</summary>
    public static AutoFreq? Current()
    {
        var s = AppSettings.Current;
        if (s.AutoFreq != null || s.LegacyChecked) return s.AutoFreq;

        // Look for the tasks of 1.5 / 1.6, but only take over the ones that start THIS copy of the app: another copy
        // (for example the Store version next to a downloaded exe) keeps its own tasks.
        AutoFreq? found = null;
        var (code, xml) = Schtasks($"/Query /TN \"{LegacyLogonTask}\" /XML");
        if (code == 0)
        {
            if (!StartsThisCopy(xml)) return null;
            found = xml.Contains(AutoCheck.DailyFlag) ? AutoFreq.Daily : AutoFreq.Startup;
        }
        else
        {
            var (wcode, wxml) = Schtasks($"/Query /TN \"{WeeklyTask}\" /XML");
            if (wcode == 0)
            {
                if (!StartsThisCopy(wxml)) return null;
                found = AutoFreq.Weekly;
            }
        }
        s.LegacyChecked = true;
        if (found is AutoFreq f) { Install(f, removeOnFailure: false); return s.AutoFreq; }
        s.Save();
        return null;
    }

    static string? CommandOf(string xml)
    {
        var m = Regex.Match(xml, "<Command>(.*?)</Command>", RegexOptions.Singleline);
        return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value.Trim()) : null;
    }

    static bool StartsThisCopy(string taskXml) => string.Equals(CommandOf(taskXml), ExePath(), StringComparison.OrdinalIgnoreCase);
    public static bool IsEnabled() => Current() != null;

    /// <summary>The startup entry exists when the automatic check runs at startup or daily, or when "launch at startup" is on.</summary>
    public static bool StartupNeeded(AppSettings s) => s.LaunchAtStartup || s.AutoFreq is AutoFreq.Startup or AutoFreq.Daily;

    /// <summary>Brings the startup entry in line with the settings. Returns null on success, or a short reason.</summary>
    public static string? SyncStartup() => StartupEntry.Set(StartupNeeded(AppSettings.Current));

    /// <summary>True when the startup entry or the weekly task point to another copy of the app (moved or updated).</summary>
    public static bool NeedsRefresh()
    {
        var s = AppSettings.Current;
        string exe = ExePath();
        if (!PackageInfo.IsPackaged && StartupNeeded(s) && StartupEntry.StoredCommand() is string stored
            && !string.Equals(stored, StartupEntry.Command(exe), StringComparison.OrdinalIgnoreCase)) return true;
        if (s.AutoFreq is AutoFreq.Daily or AutoFreq.Weekly)
        {
            var (code, xml) = Schtasks($"/Query /TN \"{WeeklyTask}\" /XML");
            if (code != 0) return true;
            return CommandOf(xml) is string c && !string.Equals(c, exe, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    /// <summary>Turns the automatic check on with one frequency. Returns null on success, or the reason of the failure.</summary>
    public static string? Install(AutoFreq freq, bool removeOnFailure = true)
    {
        var s = AppSettings.Current;
        bool weekly = freq != AutoFreq.Startup;
        if (weekly)
        {
            var tmp = Path.Combine(Path.GetTempPath(), $"pulsecheck-task-{Guid.NewGuid():N}.xml");
            try
            {
                File.WriteAllText(tmp, BuildWeeklyXml(ExePath(), WindowsIdentity.GetCurrent().Name), Encoding.Unicode);
                var (code, o) = Schtasks($"/Create /TN \"{WeeklyTask}\" /XML \"{tmp}\" /F");
                if (code != 0) { if (removeOnFailure) Remove(); return o; }
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
        else Schtasks($"/Delete /TN \"{WeeklyTask}\" /F");
        Schtasks($"/Delete /TN \"{LegacyLogonTask}\" /F");

        var previous = s.AutoCheck;
        s.AutoFreq = freq; s.LegacyChecked = true; s.Save();
        var err = SyncStartup();
        if (err != null)
        {
            s.AutoCheck = previous; s.Save();
            if (removeOnFailure) Remove();
            return err;
        }
        return null;
    }

    /// <summary>Turns the automatic check off and removes everything it created.</summary>
    public static void Remove()
    {
        Schtasks($"/Delete /TN \"{WeeklyTask}\" /F");
        Schtasks($"/Delete /TN \"{LegacyLogonTask}\" /F");
        var s = AppSettings.Current;
        s.AutoCheck = null; s.LegacyChecked = true; s.Save();
        SyncStartup();
    }
}
