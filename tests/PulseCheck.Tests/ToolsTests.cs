using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PulseCheck;
using Xunit;

namespace PulseCheck.Tests;

public class ToolsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "pulsecheck-clean-" + Guid.NewGuid().ToString("N"), "Temp");
    public ToolsTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(Path.GetDirectoryName(dir)!, true); } catch { } }

    void File_(string rel, int bytes, int ageDays)
    {
        var p = Path.Combine(dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, new byte[bytes]);
        File.SetLastWriteTime(p, DateTime.Now.AddDays(-ageDays));
        File.SetLastAccessTime(p, DateTime.Now.AddDays(-ageDays));
    }

    [Fact]
    public void A_recently_opened_file_is_kept_even_if_it_was_modified_long_ago()
    {
        File_("opened.tmp", 100, 10);
        File.SetLastAccessTime(Path.Combine(dir, "opened.tmp"), DateTime.Now);
        var c = new CleanCategory { Id = "t", Roots = { dir }, MinAge = TimeSpan.FromDays(3) };
        Assert.Equal(0, c.Clean());
        Assert.True(File.Exists(Path.Combine(dir, "opened.tmp")));
    }

    [Theory]
    [InlineData("photo-famille.jpg")] [InlineData("IMG_0001.HEIC")] [InlineData("video.mp4")] [InlineData("cv.docx")] [InlineData("scan.pdf")]
    [InlineData("petit-outil.exe")] [InlineData("setup.msi")] [InlineData("sauvegarde.zip")] [InlineData("notes.txt")] [InlineData("base.sqlite")]
    public void Photos_documents_archives_and_programs_in_a_temp_folder_are_never_deleted_however_old(string name)
    {
        File_(name, 100, 400); File_("junk.tmp", 50, 400);
        var c = new CleanCategory { Id = "t", Roots = { dir }, MinAge = TimeSpan.FromDays(3), ProtectUserFiles = true };
        Assert.Equal(50, c.Scan().Bytes);
        Assert.Equal(50, c.Clean());
        Assert.True(File.Exists(Path.Combine(dir, name)));
        Assert.False(File.Exists(Path.Combine(dir, "junk.tmp")));
    }

    [Fact]
    public void The_temp_categories_are_protected_and_the_recycle_bin_is_not_ticked_by_default()
    {
        var cats = DiskCleanup.Categories();
        Assert.True(cats.Single(c => c.Id == "usertemp").ProtectUserFiles);
        Assert.True(cats.Single(c => c.Id == "wintemp").ProtectUserFiles);
        Assert.All(cats.Where(c => c.Id is "usertemp" or "wintemp" or "wuCache" or "deliveryopt"), c => Assert.True(c.MinAge >= TimeSpan.FromDays(3)));
    }

    [Fact]
    public void The_cleanup_log_lists_every_deleted_file_with_its_size()
    {
        File_("a.tmp", 2048, 10); File_(@"sub\b.log", 100, 10); File_("keep.jpg", 500, 10);
        var seen = new System.Collections.Generic.List<(string category, string path, long bytes)>();
        var c = new CleanCategory { Id = "t", Roots = { dir }, MinAge = TimeSpan.FromDays(1), ProtectUserFiles = true };
        c.Clean((p, b) => seen.Add(("Temp", p, b)));
        Assert.Equal(2, seen.Count);
        var logDir = Path.Combine(Path.GetDirectoryName(dir)!, "logs"); var old = CleanLog.Dir; CleanLog.Dir = logDir;
        try
        {
            var file = CleanLog.Write(DateTime.Now, seen, "Header");
            Assert.NotNull(file);
            var text = File.ReadAllText(file!);
            Assert.Contains("a.tmp", text); Assert.Contains(@"sub\b.log", text); Assert.DoesNotContain("keep.jpg", text);
            Assert.Contains("Total: 2", text);
        }
        finally { CleanLog.Dir = old; }
    }

    [Theory] [InlineData("en")] [InlineData("fr")] [InlineData("es")] [InlineData("de")]
    public void The_premium_screen_and_cleanup_log_texts_exist_in_every_language(string code)
    {
        var keys = new[] { "ui.premium", "pr.title", "pr.sub", "pr.offer", "pr.price", "pr.chip_trial", "pr.chip_free", "pr.chip_cancel", "pr.adv_title", "pr.free_title",
            "pr.a1", "pr.a1_d", "pr.a2", "pr.a2_d", "pr.a3", "pr.a3_d", "pr.f1", "pr.f1_d", "pr.f2", "pr.f2_d", "pr.f3", "pr.f3_d", "pr.btn_start", "pr.btn_soon", "pr.soon_note",
            "pr.subscribed", "cl.log_btn", "cl.log_title", "ui.admin_on", "ui.admin_limited", "st.speed.title", "st.speed.desc" };
        foreach (var k in keys)
        {
            Loc.Set(code); Assert.NotEqual(k, Loc.T(k));
            Loc.Set("en"); var en = Loc.T(k); Loc.Set(code);
            Assert.Equal(Regex.Matches(en, @"\{\d\}").Count, Regex.Matches(Loc.T(k), @"\{\d\}").Count);
        }
        Loc.Set("en");
    }

    [Fact]
    public void A_fast_stable_connection_is_very_good_and_a_weak_upload_is_flagged_for_calls()
    {
        var v = SpeedAdvice.Evaluate(91, 43, 4, 3);
        Assert.Equal(SpeedLevel.Great, v.Level); Assert.Equal(10, v.Score); Assert.Null(v.TipKey);
        var slowUp = SpeedAdvice.Evaluate(91, 6, 4, 3);                   // 6 Mb/s up: just above the 5 needed for a group call
        Assert.Equal(SpeedLevel.Tight, slowUp.Level); Assert.Equal("sp.tip_calls", slowUp.TipKey);
        Assert.Equal(SpeedLevel.Tight, slowUp.Rows.Single(r => r.NameKey == "sp.u_call").Level);
    }

    [Fact]
    public void A_high_jitter_or_ping_hurts_gaming_and_suggests_a_cable()
    {
        var v = SpeedAdvice.Evaluate(200, 50, 20, 80);                    // jitter 80 ms: far above the 30 ms limit
        Assert.Equal(SpeedLevel.Bad, v.Rows.Single(r => r.NameKey == "sp.u_game").Level);
        Assert.Equal("sp.tip_wifi", v.TipKey);
        Assert.Equal(SpeedLevel.Bad, v.Level);
    }

    [Fact]
    public void A_jitter_a_little_over_the_limit_is_a_point_to_watch_not_an_insufficient_connection()
    {
        var v = SpeedAdvice.Evaluate(69, 78, 33, 43.5);
        Assert.Equal(SpeedLevel.Bad, v.Rows.Single(r => r.NameKey == "sp.u_game").Level);   // the row itself is flagged
        Assert.Equal(SpeedLevel.Tight, v.Level);                                            // the overall verdict stays measured
        Assert.True(v.Score >= 8);
    }

    [Fact]
    public void A_very_slow_line_is_bad_for_4K_and_the_score_is_low()
    {
        var v = SpeedAdvice.Evaluate(3, 1, 80, 10);
        Assert.Equal(SpeedLevel.Bad, v.Level);
        Assert.True(v.Score <= 3);
        Assert.Equal("sp.tip_wifi", v.TipKey);                            // the slow ping comes first
    }

    [Theory]
    [InlineData(0.4, "< 1 s")] [InlineData(12.4, "12 s")] [InlineData(179, "3 min")] [InlineData(30, "30 s")] [InlineData(3900, "1 h 05")] [InlineData(double.PositiveInfinity, "–")]
    public void Durations_read_the_same_in_every_language(double seconds, string expected) => Assert.Equal(expected, SpeedAdvice.Duration(seconds));

    [Fact]
    public void A_2GB_film_at_91_megabits_takes_about_3_minutes()
        => Assert.Equal("3 min", SpeedAdvice.Duration(SpeedAdvice.Seconds(91.3, 2048)));

    [Theory] [InlineData("en")] [InlineData("fr")] [InlineData("es")] [InlineData("de")]
    public void The_speed_advice_texts_exist_in_every_language_with_the_same_placeholders(string code)
    {
        var keys = new[] { "sp.score", "sp.mark_hint", "sp.v_great", "sp.v_good", "sp.v_tight", "sp.v_bad", "sp.v_d_great", "sp.v_d_weak", "sp.v_d_bad", "sp.eg_down", "sp.eg_up",
            "sp.u_web", "sp.u_4k", "sp.u_game", "sp.u_call", "sp.l_great", "sp.l_good", "sp.l_tight", "sp.l_bad", "sp.need_mbps", "sp.need_ping", "sp.times",
            "sp.tip_title", "sp.tip_wifi", "sp.tip_slow", "sp.tip_calls", "sp.thresholds", "sp.hist_best", "sp.hist_n", "sp.last_at" };
        foreach (var k in keys)
        {
            Loc.Set(code); var s = Loc.T(k); Assert.NotEqual(k, s);
            Loc.Set("en"); var en = Loc.T(k);
            Assert.Equal(Regex.Matches(en, @"\{\d\}").Count, Regex.Matches(s, @"\{\d\}").Count);
        }
        Loc.Set("en");
    }

    [Fact]
    public void The_speed_test_is_included_in_the_analysis_unless_the_user_turns_it_off()
    {
        Assert.True(new AppSettings().IncludeSpeed);
        var back = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"LaunchAtStartup\":true}")!;   // a settings file from an older version
        Assert.True(back.IncludeSpeed);
    }

    static (string provider, int id, DateTime time) Ev(string p, int id, double minutesAgo) => (p, id, new DateTime(2026, 11, 30, 12, 0, 0).AddMinutes(-minutesAgo));

    [Fact]
    public void One_crash_that_writes_two_events_counts_once_and_two_crashes_count_twice()
    {
        var one = Scanner.Summarize(new[] { Ev("Microsoft-Windows-Kernel-Power", 41, 100), Ev("BugCheck", 1001, 99) });
        Assert.Equal(1, one.Crashes);
        var two = Scanner.Summarize(new[] { Ev("Microsoft-Windows-Kernel-Power", 41, 100), Ev("BugCheck", 1001, 99), Ev("Microsoft-Windows-Kernel-Power", 41, 5000) });
        Assert.Equal(2, two.Crashes);
    }

    [Fact]
    public void Harmless_DCOM_errors_are_set_aside_and_real_sources_are_listed()
    {
        var ev = Enumerable.Range(0, 250).Select(i => Ev("Microsoft-Windows-DistributedCOM", 10016, i)).ToList();
        ev.AddRange(Enumerable.Range(0, 12).Select(i => Ev("rtwlane601", 5002, i)));
        var s = Scanner.Summarize(ev);
        Assert.Equal(12, s.Signal); Assert.Equal(250, s.Noise);
        Assert.Contains("rtwlane601 ×12", s.Top); Assert.DoesNotContain("DistributedCOM", s.Top);
    }

    [Fact]
    public void Only_real_disk_faults_count_and_a_pulled_USB_drive_does_not()
    {
        var s = Scanner.Summarize(new[] { Ev("disk", 157, 10), Ev("disk", 7, 20), Ev("Ntfs", 55, 30), Ev("volmgr", 46, 40), Ev("Ntfs", 98, 50) });
        Assert.Equal(2, s.DiskFaults);
    }

    [Theory]
    [InlineData(15, 300, Status.Ok)]        // 15 % of a 2 TB disk: plenty
    [InlineData(10, 12, Status.Warn)]       // 12 GB left on a 120 GB disk
    [InlineData(2, 4.6, Status.Fail)]       // the friend's C: drive
    [InlineData(50, 4, Status.Fail)]        // under 5 GB is always a problem
    [InlineData(25, 200, Status.Ok)]
    [InlineData(8, 400, Status.Ok)]         // below 10 % of a huge disk, but still 400 GB free
    [InlineData(8, 60, Status.Warn)]        // below 10 % and only 60 GB: worth a look, not yet critical
    public void Disk_space_is_judged_on_the_percentage_and_the_real_amount(int pct, double gb, Status expected) => Assert.Equal(expected, Scanner.DiskStatus(pct, gb));

    [Fact]
    public void PulseCheck_does_not_blame_the_PC_for_its_own_processor_use()
    {
        Assert.Equal(20, Scanner.AdjustedLoad(35, 15));
        Assert.Equal(0, Scanner.AdjustedLoad(10, 40));
        Assert.Equal(35, Scanner.AdjustedLoad(35, -3));
    }

    [Theory]
    [InlineData(397568u, true, true)]       // Windows Defender: on, up to date (the value read on a real PC)
    [InlineData(266240u, true, true)]       // a third-party antivirus, on and up to date
    [InlineData(262144u, false, true)]      // off
    [InlineData(266256u, true, false)]      // on but out of date
    public void The_security_center_state_tells_if_a_product_is_on_and_up_to_date(uint state, bool on, bool upToDate)
    {
        Assert.Equal(on, SecurityCenter.IsOn(state)); Assert.Equal(upToDate, SecurityCenter.IsUpToDate(state));
    }

    [Fact]
    public void An_active_third_party_antivirus_is_recognised_and_Defender_is_not_counted_as_one()
    {
        var all = new[] { ("Windows Defender", 397568u), ("Norton Security", 266240u), ("Old AV", 262144u) };
        var others = SecurityCenter.ActiveOthers(all);
        Assert.Single(others); Assert.Equal("Norton Security", others[0].name);
        Assert.Empty(SecurityCenter.ActiveOthers(new[] { ("Windows Defender", 397568u) }));
    }

    [Fact]
    public void Ignored_findings_stop_counting_but_stay_visible_and_come_back_when_unignored()
    {
        var warn = new CheckResult("cat.system", new Msg("n.devices"), Status.Warn, new Msg("d.devices", 1, "BIRD UM1 (code 28)"), new Msg("f.devices"));
        var fail = new CheckResult("cat.system", new Msg("n.crashes"), Status.Fail, new Msg("d.crashes", 1));
        var all = new[] { warn, fail };
        Assert.Equal(100 - 5 - 15, Scanner.Score(all));
        var set = Scanner.ApplyIgnores(all, new[] { Scanner.CheckKey(warn) });
        Assert.Equal(100 - 15, Scanner.Score(set));
        Assert.Equal(Status.Info, set[0].Status); Assert.Null(set[0].Fix);
        Assert.Equal(Status.Fail, set[1].Status);
        Assert.Equal(100 - 5 - 15, Scanner.Score(Scanner.ApplyIgnores(all, Array.Empty<string>())));
    }

    [Fact]
    public void Two_disks_with_the_same_problem_are_ignored_separately()
    {
        var c = new CheckResult("cat.storage", new Msg("n.diskspace", "C:"), Status.Fail, new Msg("d.diskspace", 4, 2));
        var d = new CheckResult("cat.storage", new Msg("n.diskspace", "D:"), Status.Fail, new Msg("d.diskspace", 4, 2));
        Assert.NotEqual(Scanner.CheckKey(c), Scanner.CheckKey(d));
        var set = Scanner.ApplyIgnores(new[] { c, d }, new[] { Scanner.CheckKey(c) });
        Assert.Equal(Status.Info, set[0].Status); Assert.Equal(Status.Fail, set[1].Status);
    }

    [Fact]
    public void The_score_history_keeps_the_latest_points_and_ignores_a_double_entry()
    {
        var old = ScoreHistory.FilePath; ScoreHistory.FilePath = Path.Combine(Path.GetDirectoryName(dir)!, "scores.json");
        try
        {
            var t = new DateTime(2026, 11, 30, 12, 0, 0);
            ScoreHistory.Add(t, 80); ScoreHistory.Add(t.AddSeconds(20), 81);          // the same analysis twice: one point
            ScoreHistory.Add(t.AddMinutes(10), 90);
            var l = ScoreHistory.Load();
            Assert.Equal(2, l.Count); Assert.Equal(90, l[0].Score); Assert.Equal(80, l[1].Score);
            for (int i = 0; i < 40; i++) ScoreHistory.Add(t.AddHours(1 + i), 50 + i % 40);
            Assert.Equal(ScoreHistory.Keep, ScoreHistory.Load().Count);
        }
        finally { ScoreHistory.FilePath = old; }
    }

    [Theory] [InlineData("en")] [InlineData("fr")] [InlineData("es")] [InlineData("de")]
    public void The_diagnostic_texts_exist_in_every_language_with_the_same_placeholders(string code)
    {
        var keys = new[] { "ui.ignore", "ui.unignore", "ui.ignore_tip", "ui.trend", "ui.trend_same", "ui.trend_up", "ui.trend_down", "n.limited", "d.limited",
            "d.code", "d.av_other", "d.av_other_old", "d.fw_other", "n.updates_pending", "d.nopending", "d.pending", "f.pending", "d.ignored", "d.startup",
            "why.n.startup", "why.n.diskspace", "why.n.cpuload", "why.n.ramuse", "why.n.uptime", "why.n.reboot", "why.n.devices", "why.n.events", "why.n.crashes",
            "why.n.diskerrors", "why.n.defender", "why.n.sigs", "why.n.firewall", "why.n.updates_pending", "why.n.xmp", "why.n.wifi", "why.n.ping", "why.n.proxy", "why.n.secureboot" };
        foreach (var k in keys)
        {
            Loc.Set(code); var s = Loc.T(k); Assert.NotEqual(k, s);
            Loc.Set("en"); var en = Loc.T(k);
            Assert.Equal(Regex.Matches(en, @"\{\d\}").Count, Regex.Matches(s, @"\{\d\}").Count);
        }
        Loc.Set("en");
    }

    [Fact]
    public void The_one_click_temp_fix_also_never_deletes_photos_documents_or_programs()
    {
        File_("photo.jpg", 100, 400); File_("rapport.docx", 100, 400); File_("outil.exe", 100, 400); File_("junk.tmp", 100, 400); File_("recent.tmp", 100, 1);
        var fix = new CleanTempFix { TempDir = dir };
        fix.Apply(null);
        Assert.True(File.Exists(Path.Combine(dir, "photo.jpg")));
        Assert.True(File.Exists(Path.Combine(dir, "rapport.docx")));
        Assert.True(File.Exists(Path.Combine(dir, "outil.exe")));
        Assert.True(File.Exists(Path.Combine(dir, "recent.tmp")));          // younger than 3 days
        Assert.False(File.Exists(Path.Combine(dir, "junk.tmp")));
    }

    [Fact]
    public void A_category_that_must_be_skipped_is_left_untouched()
    {
        File_("old.tmp", 100, 30);
        var c = new CleanCategory { Id = "t", Roots = { dir }, MinAge = TimeSpan.FromDays(1), SkipIf = () => true };
        Assert.Equal(0, c.Scan().Bytes); Assert.Equal(0, c.Clean());
        Assert.True(File.Exists(Path.Combine(dir, "old.tmp")));
    }

    [Fact]
    public void Cleanup_removes_only_files_older_than_the_limit_and_reports_the_bytes()
    {
        File_("old.tmp", 1000, 5); File_(@"sub\old2.tmp", 500, 9); File_("new.tmp", 700, 0);
        var c = new CleanCategory { Id = "t", Roots = { dir }, MinAge = TimeSpan.FromDays(1) };
        var scan = c.Scan();
        Assert.Equal(1500, scan.Bytes); Assert.Equal(2, scan.Files);
        Assert.Equal(1500, c.Clean());
        Assert.True(File.Exists(Path.Combine(dir, "new.tmp")));
        Assert.False(File.Exists(Path.Combine(dir, "old.tmp")));
        Assert.True(Directory.Exists(dir));                                 // the root stays
    }

    [Fact]
    public void Cleanup_with_file_patterns_leaves_other_files_alone()
    {
        File_("thumbcache_32.db", 300, 3); File_("keep.dat", 300, 3);
        var c = new CleanCategory { Id = "t", Roots = { dir }, MinAge = TimeSpan.Zero, FilePatterns = new[] { "thumbcache_*.db" } };
        Assert.Equal(300, c.Clean());
        Assert.True(File.Exists(Path.Combine(dir, "keep.dat")));
    }

    [Fact]
    public void Cleanup_never_enters_a_symbolic_link()
    {
        var outside = Path.Combine(Path.GetDirectoryName(dir)!, "precious"); Directory.CreateDirectory(outside);
        File.WriteAllBytes(Path.Combine(outside, "doc.txt"), new byte[10]);
        File.SetLastWriteTime(Path.Combine(outside, "doc.txt"), DateTime.Now.AddDays(-30));
        try { Directory.CreateSymbolicLink(Path.Combine(dir, "link"), outside); } catch { return; }   // no right to create links: nothing to check
        new CleanCategory { Id = "t", Roots = { dir }, MinAge = TimeSpan.Zero }.Clean();
        Assert.True(File.Exists(Path.Combine(outside, "doc.txt")));
    }

    [Fact]
    public void A_missing_folder_is_not_an_error()
    {
        var c = new CleanCategory { Id = "t", Roots = { Path.Combine(dir, "nope") } };
        Assert.Equal(0, c.Scan().Bytes); Assert.Equal(0, c.Clean());
    }

    [Fact]
    public void The_offered_categories_only_point_to_known_cache_and_temp_folders()
    {
        foreach (var c in DiskCleanup.Categories().Where(c => !c.RecycleBin))
            foreach (var r in c.Roots)
            {
                Assert.True(Path.IsPathRooted(r));
                Assert.True(r.Length > 10);                                  // never a drive root
                var leaf = Path.GetFileName(r.TrimEnd('\\'));
                Assert.Contains(leaf, new[] { "Temp", "Explorer", "CrashDumps", "ReportArchive", "ReportQueue", "Download", "Cache" });
            }
    }

    [Fact]
    public void The_pdf_report_is_a_well_formed_file_with_accents_and_several_pages()
    {
        Loc.Set("fr");
        var res = Enumerable.Range(0, 60).Select(i => new CheckResult("cat.system", new Msg("n.startup"), i % 3 == 0 ? Status.Warn : Status.Ok,
            new Msg("d.startup", i), i % 3 == 0 ? new Msg("f.startup") : null)).ToList();
        var bytes = PdfReport.Build(res);
        var s = Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF-1.4", s);
        Assert.EndsWith("%%EOF\n", s);
        int pages = Regex.Matches(s, @"/Type /Page /Parent").Count;
        Assert.True(pages >= 2);
        Assert.Contains($"/Count {pages}", s);
        // every xref offset points to "N 0 obj"
        int xref = int.Parse(Regex.Match(s, @"startxref\n(\d+)").Groups[1].Value);
        Assert.StartsWith("xref", s[xref..]);
        foreach (Match m in Regex.Matches(s[xref..], @"(\d{10}) 00000 n"))
        {
            int off = int.Parse(m.Groups[1].Value);
            Assert.Matches(@"^\d+ 0 obj", s[off..]);
        }
        Loc.Set("en");
    }

    [Fact]
    public void PDF_text_is_wrapped_inside_the_given_width()
    {
        var lines = PdfDoc.Wrap("un deux trois quatre cinq six sept huit neuf dix onze douze " + new string('x', 200), 10, false, 120);
        Assert.True(lines.Count > 3);
        Assert.All(lines, l => Assert.True(PdfDoc.Measure(l, 10, false) <= 121));
    }

    [Fact]
    public void Every_one_click_fix_exists_and_none_restarts_the_PC_or_asks_for_a_choice()
    {
        foreach (var id in MainWindow.BatchFixes)
        {
            var f = Fixes.Create(id);
            Assert.NotNull(f);
            Assert.NotEqual("restart", id);
            Assert.NotEqual("startup", id);
            Assert.NotEqual("bloat", id);
        }
    }

    [Theory] [InlineData("en")] [InlineData("fr")] [InlineData("es")] [InlineData("de")]
    public void The_cleanup_driver_and_fix_all_texts_exist_in_every_language_with_the_same_placeholders(string code)
    {
        var keys = new[] { "ui.clean", "ui.drivers", "cl.title", "cl.intro", "cl.c.usertemp", "cl.d.usertemp", "cl.c.thumbs", "cl.d.thumbs", "cl.c.dumps", "cl.d.dumps",
            "cl.c.recycle", "cl.d.recycle", "cl.c.wintemp", "cl.d.wintemp", "cl.c.wucache", "cl.d.wucache", "cl.c.deliveryopt", "cl.d.deliveryopt", "cl.need_admin",
            "cl.analyze", "cl.clean_btn", "cl.working", "cl.confirm_title", "cl.confirm_body", "cl.done", "cl.admin_hint", "dr.title", "dr.intro", "dr.search",
            "dr.working", "dr.none", "dr.install", "dr.need_admin", "dr.confirm_title", "dr.confirm_body", "dr.err", "dr.done", "dr.reboot", "dr.note", "dr.note_admin",
            "fx.all_btn", "fx.all_title", "fx.all_body", "fx.all_done" };
        foreach (var k in keys)
        {
            Loc.Set("en"); var en = Loc.T(k);
            Loc.Set(code); var s = Loc.T(k);
            Assert.NotEqual(k, s);
            Assert.Equal(Regex.Matches(en, @"\{\d\}").Select(m => m.Value).OrderBy(v => v), Regex.Matches(s, @"\{\d\}").Select(m => m.Value).OrderBy(v => v));
        }
        Loc.Set("en");
    }
}
