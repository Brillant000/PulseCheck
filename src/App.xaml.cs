using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace PulseCheck;

/// <summary>Writes unexpected errors to a local file. Nothing is ever sent anywhere.</summary>
public static class CrashLog
{
    public static string FilePath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseCheck", "error.log");

    public static void Write(Exception? e, string where)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var ver = typeof(CrashLog).Assembly.GetName().Version;
            File.AppendAllText(FilePath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  PulseCheck {ver}  {Environment.OSVersion}  [{where}]{Environment.NewLine}{e}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* the error log must never cause another error */ }
    }
}

public partial class App : Application
{
    int shown;
    bool silent;   // background check: never show a window, not even an error box

    /// <summary>True when Windows opened the app at sign-in (the startup entry), as opposed to the user.</summary>
    public static bool StartedAtLogon { get; private set; }

    /// <summary>Modes that render or test the app and must never relaunch themselves or show extra windows.</summary>
    static readonly string[] NoElevationFlags = { AutoCheck.Flag, StartupEntry.Flag, "--screenshot", "--auto-preview", "--elevated" };

    /// <summary>"Always run as administrator": only for a manual launch that is not already elevated.</summary>
    internal static bool ShouldElevate(string[] args, AppSettings settings, bool isAdmin, bool atLogon) =>
        settings.AlwaysAdmin && !isAdmin && !atLogon && !args.Any(a => NoElevationFlags.Contains(a));

    /// <summary>Starts a new, elevated copy. False when the user declines the Windows prompt (the app then simply opens as usual).</summary>
    static bool RelaunchElevated(string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(AutoSchedule.ExePath()) { UseShellExecute = true, Verb = "runas" };
            psi.ArgumentList.Add("--elevated");
            foreach (var a in args) psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch { return false; }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUiError;
        AppDomain.CurrentDomain.UnhandledException += (_, ev) => CrashLog.Write(ev.ExceptionObject as Exception, "domain");
        TaskScheduler.UnobservedTaskException += (_, ev) => { CrashLog.Write(ev.Exception, "task"); ev.SetObserved(); };

        var settings = AppSettings.Current;
        bool atLogon = e.Args.Contains(StartupEntry.Flag) || StartupEntry.PackagedStartupActivation();
        StartedAtLogon = atLogon;

        // Started by the scheduled task, or by the startup entry when only the automatic check is wanted: no window.
        bool silentCheck = e.Args.Contains(AutoCheck.Flag) || (atLogon && !settings.LaunchAtStartup);
        if (silentCheck)
        {
            silent = true;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            base.OnStartup(e);
            if (e.Args.Contains(AutoCheck.Flag)) _ = RunAutoCheck(e.Args.Contains(AutoCheck.DailyFlag));
            else if (settings.AutoFreq is AutoFreq.Startup or AutoFreq.Daily) _ = RunAutoCheck(settings.AutoFreq == AutoFreq.Daily);
            else { StartupEntry.Set(false); Shutdown(); }   // a leftover startup entry with nothing to do: remove it
            return;
        }

        base.OnStartup(e);
        if (ShouldElevate(e.Args, settings, Scanner.IsAdmin, atLogon) && RelaunchElevated(e.Args)) { Shutdown(); return; }

        var win = new MainWindow();
        if (atLogon) win.WindowState = WindowState.Minimized;   // opened by Windows: do not jump in front of the user
        win.Show();
    }

    async Task RunAutoCheck(bool daily)
    {
        try { await AutoCheck.RunAsync(daily, notify: true); }
        catch (Exception ex) { CrashLog.Write(ex, "auto-check"); }
        finally { Shutdown(); }
    }
    void OnUiError(object sender, DispatcherUnhandledExceptionEventArgs ev)
    {
        CrashLog.Write(ev.Exception, "ui");
        ev.Handled = true;                       // keep the app alive: the user's work (a scan result) is not lost
        if (silent) { Shutdown(1); return; }     // background check: the error is in error.log, nothing to show
        if (++shown > 3) { Shutdown(1); return; } // a loop of errors: stop instead of flooding the user
        try { MessageBox.Show(Loc.T("err.body", PackageInfo.VisiblePath(CrashLog.FilePath)), Loc.T("err.title"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        catch { }
    }
}
