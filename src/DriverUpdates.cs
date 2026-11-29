namespace PulseCheck;

/// <summary>A driver update offered by Windows Update.</summary>
public sealed record DriverUpdate(string Title, string Manufacturer, string Model, string Class, DateTime? Date, long SizeBytes, int Index);

public sealed record DriverInstallResult(int Installed, int Failed, bool RebootRequired, string? Error);

/// <summary>
/// Looks for driver updates and installs them through Windows Update itself (its Update Agent API). Only drivers that
/// Microsoft has published for this PC are offered: PulseCheck never downloads a driver from anywhere else.
/// Installing needs administrator rights.
/// </summary>
public static class DriverUpdates
{
    static dynamic NewSession() => Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", throwOnError: true)!)!;

    /// <summary>The pending driver updates, or an error text when Windows Update cannot be reached.</summary>
    public static (List<DriverUpdate> list, string? error) Search()
    {
        var list = new List<DriverUpdate>();
        try
        {
            dynamic session = NewSession();
            dynamic searcher = session.CreateUpdateSearcher();
            dynamic found = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
            int n = found.Updates.Count;
            for (int i = 0; i < n; i++)
            {
                dynamic u = found.Updates.Item(i);
                DateTime? date = null;
                try { date = (DateTime)u.DriverVerDate; } catch { }
                long size = 0;
                try { size = (long)Convert.ToDouble(u.MaxDownloadSize); } catch { }
                list.Add(new DriverUpdate((string)u.Title, SafeStr(() => (string)u.DriverManufacturer), SafeStr(() => (string)u.DriverModel),
                                          SafeStr(() => (string)u.DriverClass), date, size, i));
            }
            return (list, null);
        }
        catch (Exception e) { return (list, e.Message); }
    }

    static string SafeStr(Func<string> f) { try { return f() ?? ""; } catch { return ""; } }

    /// <summary>Downloads and installs the chosen updates (by their <see cref="DriverUpdate.Index"/> in a fresh search).</summary>
    public static DriverInstallResult Install(IReadOnlyCollection<DriverUpdate> chosen)
    {
        try
        {
            dynamic session = NewSession();
            dynamic searcher = session.CreateUpdateSearcher();
            dynamic found = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
            dynamic toInstall = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl", throwOnError: true)!)!;
            var titles = chosen.Select(c => c.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int n = found.Updates.Count;
            for (int i = 0; i < n; i++)
            {
                dynamic u = found.Updates.Item(i);
                if (!titles.Contains((string)u.Title)) continue;
                try { if (!(bool)u.EulaAccepted) u.AcceptEula(); } catch { }
                toInstall.Add(u);
            }
            if ((int)toInstall.Count == 0) return new DriverInstallResult(0, 0, false, null);

            dynamic dl = session.CreateUpdateDownloader();
            dl.Updates = toInstall;
            dl.Download();

            dynamic inst = session.CreateUpdateInstaller();
            inst.Updates = toInstall;
            dynamic r = inst.Install();
            int ok = 0, bad = 0;
            for (int i = 0; i < (int)toInstall.Count; i++)
            {
                int code = (int)r.GetUpdateResult(i).ResultCode;     // 2 = succeeded, 3 = succeeded with errors
                if (code is 2 or 3) ok++; else bad++;
            }
            return new DriverInstallResult(ok, bad, (bool)r.RebootRequired, null);
        }
        catch (Exception e) { return new DriverInstallResult(0, 0, false, e.Message); }
    }
}
