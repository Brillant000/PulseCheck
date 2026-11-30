namespace PulseCheck;

/// <summary>The Windows updates waiting to be installed, asked to Windows Update itself.</summary>
public static class PendingUpdates
{
    /// <summary>The titles of the pending updates, or null when Windows Update cannot be asked (offline, blocked, too slow).</summary>
    public static List<string>? Search(TimeSpan timeout)
    {
        try
        {
            var task = Task.Run(() =>
            {
                dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", throwOnError: true)!)!;
                dynamic searcher = session.CreateUpdateSearcher();
                searcher.Online = false;                                      // what Windows already knows: fast and works offline
                dynamic found = searcher.Search("IsInstalled=0 and Type='Software' and IsHidden=0");
                var titles = new List<string>();
                int n = found.Updates.Count;
                for (int i = 0; i < n; i++) titles.Add((string)found.Updates.Item(i).Title);
                return titles;
            });
            return task.Wait(timeout) ? task.Result : null;
        }
        catch { return null; }
    }
}
