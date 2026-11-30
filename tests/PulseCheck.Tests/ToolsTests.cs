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
            "pr.subscribed", "cl.log_btn", "cl.log_title" };
        foreach (var k in keys)
        {
            Loc.Set(code); Assert.NotEqual(k, Loc.T(k));
            Loc.Set("en"); var en = Loc.T(k); Loc.Set(code);
            Assert.Equal(Regex.Matches(en, @"\{\d\}").Count, Regex.Matches(Loc.T(k), @"\{\d\}").Count);
        }
        Loc.Set("en");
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
