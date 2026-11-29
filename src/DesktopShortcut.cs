namespace PulseCheck;

/// <summary>The PulseCheck icon on the user's Desktop.</summary>
public static class DesktopShortcut
{
    /// <summary>Tests point this at a throw-away folder.</summary>
    public static string Folder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public static string LinkPath => Path.Combine(Folder, "PulseCheck.lnk");

    public static bool Exists() => File.Exists(LinkPath);

    /// <summary>Creates or removes the shortcut. Returns null on success, or a short reason.</summary>
    public static string? Set(bool on, string? exe = null)
    {
        try
        {
            if (!on)
            {
                if (File.Exists(LinkPath)) File.Delete(LinkPath);
                return null;
            }
            exe ??= Environment.ProcessPath ?? "PulseCheck.exe";
            var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell unavailable");
            dynamic shell = Activator.CreateInstance(type)!;
            dynamic link = shell.CreateShortcut(LinkPath);
            if (PackageInfo.IsPackaged && PackageInfo.FamilyName is string family)
            {
                // a packaged app is started through its AppUserModelId, not through the exe inside the package folder
                link.TargetPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                link.Arguments = $"shell:AppsFolder\\{family}!PulseCheck";
                link.IconLocation = exe + ",0";
            }
            else
            {
                link.TargetPath = exe;
                link.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
                link.IconLocation = exe + ",0";
            }
            link.Description = "PulseCheck";
            link.Save();
            return null;
        }
        catch (Exception e) { return e.Message; }
    }
}
