using System.Runtime.CompilerServices;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace PulseCheck;

/// <summary>
/// The "PulseCheck" line of Task Manager > Startup apps (and Windows Settings > Apps > Startup).
/// Installed from a regular exe: a value under HKCU\...\Run. From the Store package the registry is private to the package,
/// so Windows' own StartupTask (declared in the manifest) is used instead. Opening this way passes <see cref="Flag"/>.
/// </summary>
public static class StartupEntry
{
    public const string Name = "PulseCheck";
    public const string TaskId = "PulseCheckStartup";
    public const string Flag = "--startup";

    /// <summary>Tests point these at a throw-away key.</summary>
    public static string RunKeyPath { get; set; } = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static string ApprovedKeyPath { get; set; } = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static string Command(string exe) => $"\"{exe}\" {Flag}";

    /// <summary>The command stored in the Run key (regular exe only), or null.</summary>
    public static string? StoredCommand()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return k?.GetValue(Name) as string;
    }

    public static bool IsOn() => PackageInfo.IsPackaged ? PackagedEnabled() == true : StoredCommand() != null;

    /// <summary>Turns the entry on or off. Returns null on success, or a short reason.</summary>
    public static string? Set(bool on, string? exe = null)
    {
        try
        {
            if (PackageInfo.IsPackaged) return SetPackaged(on);
            using var k = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (on)
            {
                k.SetValue(Name, Command(exe ?? AutoSchedule.ExePath()));
                using var a = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath, true);   // clear a "disabled" mark left by Task Manager
                a?.DeleteValue(Name, false);
            }
            else k.DeleteValue(Name, false);
            return null;
        }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>True when Windows started this packaged app at sign-in.</summary>
    public static bool PackagedStartupActivation() => PackageInfo.IsPackaged && IsStartupKind();

    // ---- Windows Runtime calls, kept apart so a regular exe never touches them
    [MethodImpl(MethodImplOptions.NoInlining)]
    static string? SetPackaged(bool on)
    {
        var task = StartupTask.GetAsync(TaskId).AsTask().GetAwaiter().GetResult();
        if (!on) { task.Disable(); return null; }
        var state = task.RequestEnableAsync().AsTask().GetAwaiter().GetResult();
        return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy ? null : "disabled:" + state;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool? PackagedEnabled()
    {
        try
        {
            var task = StartupTask.GetAsync(TaskId).AsTask().GetAwaiter().GetResult();
            return task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        }
        catch { return null; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool IsStartupKind()
    {
        try { return AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
        catch { return false; }
    }
}
