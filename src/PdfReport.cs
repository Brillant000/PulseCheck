using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace PulseCheck;

/// <summary>
/// A very small PDF writer: A4 pages, the standard Helvetica fonts, coloured rectangles and wrapped text.
/// No library and no external service: the file is written by this class alone.
/// </summary>
public sealed class PdfDoc
{
    public const double W = 595.28, H = 841.89, M = 42;

    readonly List<StringBuilder> pages = new();
    StringBuilder cur = null!;
    public double Y { get; set; }
    public string Title { get; set; } = "";
    public string Footer { get; set; } = "";

    static readonly Encoding Win1252 = Init();
    static Encoding Init() { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(1252); }

    static readonly Dictionary<bool, GlyphTypeface?> Faces = new();
    static readonly Dictionary<(bool, char), double> Widths = new();

    public PdfDoc() => NewPage();

    public int PageCount => pages.Count;

    public void NewPage()
    {
        cur = new StringBuilder();
        pages.Add(cur);
        Y = M;
    }

    /// <summary>Starts a new page unless <paramref name="height"/> still fits on this one.</summary>
    public void Ensure(double height)
    {
        if (Y + height > H - M - 16) NewPage();
    }

    static string Clean(string s)
    {
        s = s.Replace("→", "->").Replace("≥", ">=").Replace("≤", "<=").Replace("→", "->")
             .Replace(" ", " ").Replace(" ", " ").Replace(" ", " ");
        var sb = new StringBuilder(s.Length);
        foreach (var c in s) if (c >= ' ' || c == '\t') sb.Append(c == '\t' ? ' ' : c);
        return sb.ToString();
    }

    /// <summary>Width of a text in points, measured with Arial (metric-compatible with Helvetica).</summary>
    public static double Measure(string s, double size, bool bold)
    {
        if (!Faces.TryGetValue(bold, out var gt))
        {
            try
            {
                var tf = new Typeface(new FontFamily("Arial"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                gt = tf.TryGetGlyphTypeface(out var g) ? g : null;
            }
            catch { gt = null; }
            Faces[bold] = gt;
        }
        double sum = 0;
        foreach (var c in Clean(s))
        {
            if (!Widths.TryGetValue((bold, c), out var w))
            {
                w = 0.55;
                try { if (gt != null && gt.CharacterToGlyphMap.TryGetValue(c, out var gi)) w = gt.AdvanceWidths[gi]; } catch { }
                Widths[(bold, c)] = w;
            }
            sum += w;
        }
        return sum * size;
    }

    public static List<string> Wrap(string text, double size, bool bold, double maxWidth)
    {
        var lines = new List<string>();
        foreach (var para in Clean(text).Split('\n'))
        {
            var line = new StringBuilder();
            foreach (var word0 in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var word = word0;
                while (Measure(word, size, bold) > maxWidth && word.Length > 1)         // a word longer than the line: cut it
                {
                    int n = word.Length;
                    while (n > 1 && Measure(word[..n], size, bold) > maxWidth) n--;
                    if (line.Length > 0) { lines.Add(line.ToString()); line.Clear(); }
                    lines.Add(word[..n]); word = word[n..];
                }
                string test = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Measure(test, size, bold) > maxWidth) { lines.Add(line.ToString()); line.Clear(); line.Append(word); }
                else { line.Clear(); line.Append(test); }
            }
            lines.Add(line.ToString());
        }
        return lines;
    }

    static string Rgb(string hex)
    {
        int v = int.Parse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture, $"{((v >> 16) & 255) / 255.0:0.###} {((v >> 8) & 255) / 255.0:0.###} {(v & 255) / 255.0:0.###}");
    }

    static string Num(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);

    static string Pdfstring(string s)
    {
        var bytes = Win1252.GetBytes(Clean(s));
        var sb = new StringBuilder("(");
        foreach (var b in bytes)
        {
            char c = (char)b;
            if (c is '(' or ')' or '\\') sb.Append('\\');
            sb.Append(c);
        }
        return sb.Append(')').ToString();
    }

    /// <summary>One line of text whose top is at <paramref name="top"/> (points from the top of the page).</summary>
    public void At(double x, double top, string text, double size, bool bold, string color)
    {
        if (text.Length == 0) return;
        cur.Append($"BT {Rgb(color)} rg /{(bold ? "F2" : "F1")} {Num(size)} Tf {Num(x)} {Num(H - top - size * 0.85)} Td {Pdfstring(text)} Tj ET\n");
    }

    public void AtCentered(double x, double w, double top, string text, double size, bool bold, string color)
        => At(x + (w - Measure(text, size, bold)) / 2, top, text, size, bold, color);

    public void Rect(double x, double top, double w, double h, string color)
        => cur.Append($"{Rgb(color)} rg {Num(x)} {Num(H - top - h)} {Num(w)} {Num(h)} re f\n");

    /// <summary>A wrapped paragraph at the current position; moves down and breaks pages as needed.</summary>
    public void Paragraph(double x, double width, string text, double size, bool bold, string color, double? leading = null)
    {
        double lead = leading ?? size * 1.3;
        foreach (var l in Wrap(text, size, bold, width)) { Ensure(lead); At(x, Y, l, size, bold, color); Y += lead; }
    }

    public byte[] ToBytes()
    {
        var total = pages.Count;
        var objs = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>",
            $"<< /Title {Pdfstring(Title)} /Producer (PulseCheck) /Creator (PulseCheck) >>",
        };
        var kids = new StringBuilder();
        for (int i = 0; i < total; i++)
        {
            int pageObj = 6 + 2 * i, contentObj = 7 + 2 * i;
            kids.Append($"{pageObj} 0 R ");
            var content = new StringBuilder(pages[i].ToString());
            string foot = $"{Footer}   {i + 1}/{total}";
            content.Append($"BT {Rgb("#888888")} rg /F1 8 Tf {Num(W - M - Measure(foot, 8, false))} {Num(22)} Td {Pdfstring(foot)} Tj ET\n");
            string body = content.ToString();
            objs.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(W)} {Num(H)}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentObj} 0 R >>");
            objs.Add($"<< /Length {body.Length} >>\nstream\n{body}endstream");
        }
        objs[1] = $"<< /Type /Pages /Kids [{kids}] /Count {total} >>";

        var sb = new StringBuilder("%PDF-1.4\n%âãÏÓ\n");
        var offsets = new List<int>();
        for (int i = 0; i < objs.Count; i++)
        {
            offsets.Add(sb.Length);
            sb.Append($"{i + 1} 0 obj\n{objs[i]}\nendobj\n");
        }
        int xref = sb.Length;
        sb.Append($"xref\n0 {objs.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append($"{o:0000000000} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objs.Count + 1} /Root 1 0 R /Info 5 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }
}

/// <summary>The PulseCheck report as a PDF: the same content as the HTML report.</summary>
public static class PdfReport
{
    static string Color(Status s) => s switch { Status.Ok => "#2e9e5b", Status.Warn => "#d99a1c", Status.Fail => "#d0453a", _ => "#4a7fb5" };

    public static byte[] Build(IReadOnlyList<CheckResult> res, HardwareInfo? hw = null, Usage usage = Usage.Gaming)
    {
        var d = new PdfDoc { Title = Loc.T("ui.report_title"), Footer = "PulseCheck " + Environment.MachineName };
        double left = PdfDoc.M, width = PdfDoc.W - 2 * PdfDoc.M;

        d.At(left, d.Y, Loc.T("ui.report_title"), 22, true, "#222222"); d.Y += 30;
        d.At(left, d.Y, $"{Environment.MachineName}  -  {DateTime.Now:g}", 10, false, "#666666"); d.Y += 24;

        int fail = res.Count(r => r.Status == Status.Fail), warn = res.Count(r => r.Status == Status.Warn),
            ok = res.Count(r => r.Status == Status.Ok), score = Scanner.Score(res);
        var cards = new (string n, string label, string col)[]
        {
            (score.ToString(), Loc.T("ui.score"), score >= 85 ? "#2e9e5b" : score >= 60 ? "#d99a1c" : "#d0453a"),
            (fail.ToString(), Loc.T("ui.problems"), "#d0453a"), (warn.ToString(), Loc.T("ui.warnings"), "#d99a1c"), (ok.ToString(), Loc.T("ui.ok"), "#2e9e5b"),
        };
        double cw = (width - 3 * 10) / 4;
        for (int i = 0; i < 4; i++)
        {
            double x = left + i * (cw + 10);
            d.Rect(x, d.Y, cw, 56, "#eef1f4");
            d.AtCentered(x, cw, d.Y + 8, cards[i].n, 24, true, cards[i].col);
            d.AtCentered(x, cw, d.Y + 38, cards[i].label, 9, false, "#444444");
        }
        d.Y += 70;

        foreach (var g in res.GroupBy(r => r.Category))
        {
            d.Ensure(60);
            d.At(left, d.Y, Loc.T(g.Key), 13, true, "#222222"); d.Y += 22;
            foreach (var r in g.OrderBy(r => r.Status))
            {
                double nameW = 140, detailX = left + 70 + nameW + 10, detailW = PdfDoc.W - PdfDoc.M - detailX;
                var nameLines = PdfDoc.Wrap(r.Name.Text, 9.5, true, nameW);
                var detail = PdfDoc.Wrap(r.Detail.Text, 9.5, false, detailW);
                var fix = r.Fix == null ? new List<string>() : PdfDoc.Wrap("-> " + r.Fix.Text, 9, false, detailW);
                double lead = 12.5;
                double h = Math.Max(nameLines.Count, detail.Count + fix.Count) * lead + 10;
                d.Ensure(h);
                string word = Loc.T(r.Status switch { Status.Ok => "s.ok", Status.Warn => "s.warn", Status.Fail => "s.fail", _ => "s.info" });
                d.Rect(left, d.Y + 3, 62, 14, Color(r.Status));
                d.AtCentered(left, 62, d.Y + 5.5, word, 8, true, "#ffffff");
                for (int i = 0; i < nameLines.Count; i++) d.At(left + 70, d.Y + 4 + i * lead, nameLines[i], 9.5, true, "#222222");
                for (int i = 0; i < detail.Count; i++) d.At(detailX, d.Y + 4 + i * lead, detail[i], 9.5, false, "#333333");
                for (int i = 0; i < fix.Count; i++) d.At(detailX, d.Y + 4 + (detail.Count + i) * lead, fix[i], 9, false, "#a15c00");
                d.Y += h;
                d.Rect(left, d.Y - 3, width, 0.5, "#dddddd");
            }
            d.Y += 10;
        }

        if (hw != null)
        {
            var sugs = Advisor.Sorted(Advisor.Build(hw, usage));
            d.Ensure(60);
            d.At(left, d.Y, $"{Loc.T("a.ui.tab_adv")} - {Loc.T(Advisor.ProfileKey(usage))}", 13, true, "#222222"); d.Y += 22;
            if (sugs.Count == 0) d.Paragraph(left, width, Loc.T("a.ui.none"), 10, false, "#333333");
            foreach (var s in sugs)
            {
                d.Ensure(70);
                string chips = (s.Cost == 0 ? Loc.T("a.cost.0") : new string('$', s.Cost)) + (s.Gain != null ? "  -  " + Loc.T(s.Gain) : "");
                d.Paragraph(left, width, s.Title.Text, 11, true, "#222222");
                d.Paragraph(left, width, chips, 8.5, false, "#51616f");
                for (int i = 0; i < s.Because.Count; i++) d.Paragraph(left + 8, width - 8, $"{(char)('A' + i)}.  {s.Because[i].Text}", 9.5, false, "#51616f");
                d.Y += 2;
                d.Paragraph(left, width, "-> " + s.Action.Text, 9.5, true, "#222222");
                foreach (var n in s.Notes) d.Paragraph(left + 8, width - 8, "- " + n.Text, 9, false, "#51616f");
                d.Y += 10;
            }
            d.Paragraph(left, width, Loc.T("a.ui.estimate", GpuDb.Instance.AsOf), 8.5, false, "#888888");
        }
        d.Y += 6;
        d.Paragraph(left, width, Loc.T("ui.privacy"), 8.5, false, "#888888");
        return d.ToBytes();
    }
}
