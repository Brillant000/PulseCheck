using System.Runtime.InteropServices;

namespace PulseCheck;

/// <summary>What a cleanup category found: how many files and how many bytes they take.</summary>
public readonly record struct CleanScan(long Bytes, int Files);

/// <summary>
/// One kind of junk PulseCheck knows how to remove. The folders are fixed, well-known cache and temp locations (never a path
/// given by the user), only files older than <see cref="MinAge"/> are touched, and folder junctions or symbolic links are never entered.
/// </summary>
public sealed class CleanCategory
{
    public string Id = "", NameKey = "", DescKey = "";
    public List<string> Roots = new();
    public bool NeedsAdmin;
    public TimeSpan MinAge = TimeSpan.FromDays(1);
    /// <summary>Files directly matching these patterns (e.g. thumbcache_*.db); empty means every file under the roots.</summary>
    public string[] FilePatterns = Array.Empty<string>();
    /// <summary>The Recycle Bin is emptied through Windows itself.</summary>
    public bool RecycleBin;
    /// <summary>The counting stops after this many files so the screen never freezes on a huge folder.</summary>
    public int ScanFileLimit = 200_000;
    /// <summary>
    /// Temp folders sometimes hold things people care about (a photo opened from a mail, a tool unzipped there). In these categories
    /// pictures, videos, documents, archives, programs and databases are never deleted, however old.
    /// </summary>
    public bool ProtectUserFiles;

    public static readonly HashSet<string> ProtectedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".heic", ".heif", ".webp", ".raw", ".cr2", ".cr3", ".nef", ".arw", ".dng", ".psd", ".ai", ".svg", ".ico",
        ".mp4", ".mov", ".avi", ".mkv", ".wmv", ".webm", ".m4v", ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma",
        ".pdf", ".doc", ".docx", ".docm", ".xls", ".xlsx", ".xlsm", ".csv", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".txt", ".rtf", ".md", ".json", ".xml", ".html", ".htm",
        ".zip", ".rar", ".7z", ".tar", ".gz", ".iso", ".img", ".vhd", ".vhdx",
        ".exe", ".msi", ".msix", ".appx", ".dll", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".jar", ".py", ".lnk", ".apk",
        ".db", ".sqlite", ".mdb", ".accdb", ".kdbx", ".pst", ".ost", ".key", ".pem", ".pfx", ".wallet",
    };

    /// <summary>When it returns true the category is left alone (for example while Windows waits for a restart to finish an update).</summary>
    public Func<bool>? SkipIf;

    static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch { return true; }   // when in doubt, do not touch it
    }

    bool Matches(string file)
    {
        if (FilePatterns.Length == 0) return true;
        var name = Path.GetFileName(file);
        return FilePatterns.Any(p => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(p, name, true));
    }

    IEnumerable<FileInfo> Old()
    {
        var cutoff = DateTime.Now - MinAge;
        if (SkipIf?.Invoke() == true) yield break;
        foreach (var root in Roots)
        {
            if (!Directory.Exists(root) || IsReparsePoint(root)) continue;
            var stack = new Stack<string>(); stack.Push(root);
            while (stack.Count > 0)
            {
                var dir = stack.Pop();
                string[] files = Array.Empty<string>(), subs = Array.Empty<string>();
                try { files = Directory.GetFiles(dir); subs = Directory.GetDirectories(dir); } catch { }
                foreach (var s in subs) if (!IsReparsePoint(s)) stack.Push(s);
                foreach (var f in files)
                {
                    if (!Matches(f) || IsReparsePoint(f)) continue;
                    if (ProtectUserFiles && ProtectedExtensions.Contains(Path.GetExtension(f))) continue;
                    FileInfo? fi = null;
                    try { fi = new FileInfo(f); } catch { }
                    // neither modified nor opened recently: a file an app is still using is never a candidate
                    if (fi != null && fi.LastWriteTime < cutoff && fi.LastAccessTime < cutoff) yield return fi;
                }
            }
        }
    }

    public CleanScan Scan()
    {
        if (RecycleBin) return Native.RecycleBinSize();
        long bytes = 0; int n = 0;
        foreach (var f in Old())
        {
            try { bytes += f.Length; } catch { }
            if (++n >= ScanFileLimit) break;
        }
        return new CleanScan(bytes, n);
    }

    /// <summary>Deletes what <see cref="Scan"/> found. Returns the bytes freed; files in use are skipped.</summary>
    public long Clean(Action<string, long>? deleted = null)
    {
        if (RecycleBin)
        {
            var before = Native.RecycleBinSize();
            if (!Native.EmptyRecycleBin()) return 0;
            deleted?.Invoke($"<{before.Files}>", before.Bytes);       // the Recycle Bin is emptied by Windows: only the item count is known
            return before.Bytes;
        }
        long freed = 0;
        foreach (var f in Old().ToList())
        {
            long len = 0;
            try { len = f.Length; f.IsReadOnly = false; f.Delete(); freed += len; deleted?.Invoke(f.FullName, len); } catch { /* in use or protected: leave it */ }
        }
        // only folders that were emptied by the cleanup and are themselves old; never in a pattern-limited category (e.g. the Explorer folder)
        if (FilePatterns.Length == 0 && SkipIf?.Invoke() != true)
            foreach (var root in Roots) RemoveEmptyDirs(root, root, DateTime.Now - MinAge);
        return freed;
    }

    static void RemoveEmptyDirs(string dir, string root, DateTime cutoff)
    {
        try
        {
            foreach (var s in Directory.GetDirectories(dir))
                if (!IsReparsePoint(s)) RemoveEmptyDirs(s, root, cutoff);
            if (!string.Equals(dir, root, StringComparison.OrdinalIgnoreCase) && !IsReparsePoint(dir)
                && Directory.GetLastWriteTime(dir) < cutoff && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }
        catch { }
    }
}

/// <summary>A text file listing everything a cleanup deleted, so the result can be checked afterwards. The last 10 are kept.</summary>
public static class CleanLog
{
    public static string Dir { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseCheck", "cleanup-logs");

    /// <summary>Writes the log and returns its path (null when it cannot be written).</summary>
    public static string? Write(DateTime when, IReadOnlyList<(string category, string path, long bytes)> items, string header)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var file = Path.Combine(Dir, $"cleanup-{when:yyyyMMdd-HHmmss}.txt");
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(header).AppendLine();
            foreach (var g in items.GroupBy(i => i.category))
            {
                sb.AppendLine($"== {g.Key}: {g.Count()} / {DiskCleanup.FormatSize(g.Sum(i => i.bytes))}");
                foreach (var i in g.OrderBy(i => i.path, StringComparer.OrdinalIgnoreCase)) sb.AppendLine($"{DiskCleanup.FormatSize(i.bytes),10}  {i.path}");
                sb.AppendLine();
            }
            sb.AppendLine($"== Total: {items.Count} / {DiskCleanup.FormatSize(items.Sum(i => i.bytes))}");
            File.WriteAllText(file, sb.ToString(), new System.Text.UTF8Encoding(true));
            foreach (var old in new DirectoryInfo(Dir).GetFiles("cleanup-*.txt").OrderByDescending(f => f.Name).Skip(10)) { try { old.Delete(); } catch { } }
            return file;
        }
        catch { return null; }
    }
}

public static class DiskCleanup
{
    /// <summary>The categories offered. Those that need administrator rights are skipped (and shown as such) in a regular session.</summary>
    public static List<CleanCategory> Categories()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string userTemp = Path.GetTempPath();
        if (!CleanTempFix.IsSafeTempDir(userTemp)) userTemp = Path.Combine(local, "Temp");

        var list = new List<CleanCategory>
        {
            new() { Id = "usertemp", NameKey = "cl.c.usertemp", DescKey = "cl.d.usertemp", MinAge = TimeSpan.FromDays(3), ProtectUserFiles = true, Roots = { userTemp } },
            new() { Id = "thumbs", NameKey = "cl.c.thumbs", DescKey = "cl.d.thumbs", MinAge = TimeSpan.Zero,
                    Roots = { Path.Combine(local, "Microsoft", "Windows", "Explorer") }, FilePatterns = new[] { "thumbcache_*.db", "iconcache_*.db" } },
            new() { Id = "dumps", NameKey = "cl.c.dumps", DescKey = "cl.d.dumps", MinAge = TimeSpan.FromDays(7),
                    Roots = { Path.Combine(local, "CrashDumps"), Path.Combine(local, "Microsoft", "Windows", "WER", "ReportArchive"), Path.Combine(local, "Microsoft", "Windows", "WER", "ReportQueue") } },
            new() { Id = "recycle", NameKey = "cl.c.recycle", DescKey = "cl.d.recycle", RecycleBin = true },
            new() { Id = "wintemp", NameKey = "cl.c.wintemp", DescKey = "cl.d.wintemp", NeedsAdmin = true, MinAge = TimeSpan.FromDays(3), ProtectUserFiles = true, Roots = { Path.Combine(win, "Temp") } },
            new() { Id = "wuCache", NameKey = "cl.c.wucache", DescKey = "cl.d.wucache", NeedsAdmin = true, MinAge = TimeSpan.FromDays(7),
                    Roots = { Path.Combine(win, "SoftwareDistribution", "Download") }, SkipIf = RestartPending },
            new() { Id = "deliveryopt", NameKey = "cl.c.deliveryopt", DescKey = "cl.d.deliveryopt", NeedsAdmin = true, MinAge = TimeSpan.FromDays(3),
                    Roots = { Path.Combine(win, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache") } },
        };
        return list;
    }

    /// <summary>True while Windows waits for a restart to finish installing updates: its update files must stay where they are.</summary>
    public static bool RestartPending()
    {
        try
        {
            using var a = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            using var b = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            return a != null || b != null;
        }
        catch { return true; }   // when in doubt, do not touch it
    }

    public static string FormatSize(long bytes)
    {
        if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.0", System.Globalization.CultureInfo.CurrentUICulture) + " GB";
        if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0", System.Globalization.CultureInfo.CurrentUICulture) + " MB";
        return Math.Max(0, bytes / 1024).ToString("0", System.Globalization.CultureInfo.CurrentUICulture) + " KB";
    }
}
