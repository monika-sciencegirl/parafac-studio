using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace ParafacStudio.Core;

public enum PartKind { Title, Subtitle, Heading, SmallHeading, Text, Bullet, Quote, Figure, Table }

/// <summary>One piece of the report. The web page, the PDF and the Word file are made from the same list.</summary>
public sealed record ReportPart(PartKind Kind, string Text, Figure? Picture = null, string[]? Head = null, List<string[]>? Rows = null)
{
    /// <summary>Tables with many columns are put on a page in landscape.</summary>
    public bool Wide => Head is { Length: > 9 };
}

/// <summary>Writes the report as a Word document, without Word and without any outside library.</summary>
public static class Docx
{
    const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main", R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", Pack = "http://schemas.openxmlformats.org/package/2006/relationships";
    static string X(string s) => SecurityElement.Escape(string.Concat(s.Where(c => c >= ' ')));
    static string Run(string s, string look = "") => $"<w:r>{(look == "" ? "" : $"<w:rPr>{look}</w:rPr>")}<w:t xml:space=\"preserve\">{X(s)}</w:t></w:r>";
    static string Para(string style, string runs, string more = "") => $"<w:p><w:pPr><w:pStyle w:val=\"{style}\"/>{more}</w:pPr>{runs}</w:p>";

    /// <param name="png">Turns a chart into a PNG image.</param>
    public static void Write(string file, IReadOnlyList<ReportPart> parts, Func<Figure, byte[]> png, Action<string>? log = null, CancellationToken stop = default)
    {
        string temp = file + ".tmp"; int figure = 0, table = 0, figures = parts.Count(p => p.Kind == PartKind.Figure); bool flat = false;
        try
        {
            if (File.Exists(temp)) File.Delete(temp);
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                void Put(string name, string xml) { using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml); }
                var b = new StringBuilder($"<w:document xmlns:w=\"{W}\" xmlns:r=\"{R}\" xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><w:body>");
                foreach (var p in parts)
                {
                    stop.ThrowIfCancellationRequested();
                    if (p.Wide != flat) { b.Append($"<w:p><w:pPr><w:spacing w:before=\"0\" w:after=\"0\" w:line=\"20\" w:lineRule=\"exact\"/>{Section(flat)}</w:pPr></w:p>"); flat = p.Wide; }
                    switch (p.Kind)
                    {
                        case PartKind.Title: b.Append(Para("Title", Run(p.Text))); break;
                        case PartKind.Subtitle: b.Append(Para("Subtitle", Run(p.Text))); break;
                        case PartKind.Heading: b.Append(Para("Heading1", Run(p.Text))); break;
                        case PartKind.SmallHeading: b.Append(Para("Heading2", Run(p.Text))); break;
                        case PartKind.Bullet: b.Append(Para("ListBullet", Run(p.Text))); break;
                        case PartKind.Quote: b.Append(Para("Quote", Run(p.Text))); break;
                        case PartKind.Text: b.Append(Para("Normal", Run(p.Text))); break;
                        case PartKind.Figure:
                            log?.Invoke($"Word report: figure {++figure} of {figures}"); var f = p.Picture!;
                            using (var s = zip.CreateEntry($"word/media/figure{figure}.png", CompressionLevel.NoCompression).Open()) s.Write(png(f));
                            // 9525 units are one screen pixel. The text area is 17 x 25 cm, and the caption needs some of it.
                            double shrink = Math.Min(1, Math.Min(17 * 360000 / (f.Width * 9525), 21.5 * 360000 / (f.Height * 9525))); long w = (long)(f.Width * 9525 * shrink), h = (long)(f.Height * 9525 * shrink);
                            b.Append(Para("Picture", $"<w:r><w:drawing><wp:inline distT=\"0\" distB=\"0\" distL=\"0\" distR=\"0\"><wp:extent cx=\"{w}\" cy=\"{h}\"/><wp:docPr id=\"{figure}\" name=\"Figure {figure}\" descr=\"{X(p.Text)}\"/><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><pic:pic><pic:nvPicPr><pic:cNvPr id=\"{figure}\" name=\"figure{figure}.png\"/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill><a:blip r:embed=\"fig{figure}\"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill><pic:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{w}\" cy=\"{h}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></pic:spPr></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>"));
                            b.Append(Para("Caption", Run($"Figure {figure}. ", "<w:b/>") + Run(p.Text), "<w:spacing w:before=\"60\" w:after=\"240\"/>")); break;
                        case PartKind.Table:
                            b.Append(Para("Caption", Run($"Table {++table}. ", "<w:b/>") + Run(p.Text), "<w:keepNext/>")); Table(p); break;
                    }
                }
                b.Append(Section(flat)).Append("</w:body></w:document>"); Put("word/document.xml", b.ToString());

                void Table(ReportPart p)
                {
                    int n = p.Head!.Length, size = p.Wide ? n > 14 ? 11 : 13 : 16, room = p.Wide ? 15400 : 9638, side = p.Wide ? 40 : 80;
                    // Every column first gets the room for its longest word, so that no word is broken. What is left goes to the columns with long text.
                    double Wide(string s, bool bold) => s.Sum(q => char.IsUpper(q) || q is '_' or '%' or 'm' or 'w' ? 0.68 : q is ' ' or '.' or ',' or 'i' or 'l' ? 0.27 : 0.53) * (bold ? 1.06 : 1) * size * 10;
                    var cells = Enumerable.Range(0, n).Select(c => p.Rows!.Select(r => (Text: c < r.Length ? r[c] : "", Bold: false)).Prepend((Text: p.Head[c], Bold: true)).ToList()).ToList();
                    double[] word = [.. cells.Select(a => a.Max(t => t.Text.Split(' ').Max(q => Wide(q, t.Bold))) + 2 * side + 40)], more = [.. cells.Select((a, c) => Math.Min(room, Math.Max(0, a.Max(t => Wide(t.Text, t.Bold)) + 2 * side + 40 - word[c])))];
                    double left = Math.Max(0, room - word.Sum()), squeeze = Math.Min(1, room / word.Sum()), give = more.Sum() <= 0 ? 0 : Math.Min(1, left / more.Sum()), rest = (left - give * more.Sum()) / n;
                    int[] wide = [.. word.Select((q, c) => (int)(q * squeeze + more[c] * give + rest))]; string font = $"<w:sz w:val=\"{size}\"/><w:szCs w:val=\"{size}\"/>";
                    b.Append($"<w:tbl><w:tblPr><w:tblW w:w=\"{wide.Sum()}\" w:type=\"dxa\"/><w:tblBorders><w:top w:val=\"single\" w:sz=\"8\" w:color=\"191919\"/><w:bottom w:val=\"single\" w:sz=\"8\" w:color=\"191919\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"D9D9D9\"/></w:tblBorders><w:tblLayout w:type=\"fixed\"/><w:tblCellMar><w:left w:w=\"{side}\" w:type=\"dxa\"/><w:right w:w=\"{side}\" w:type=\"dxa\"/></w:tblCellMar></w:tblPr><w:tblGrid>").Append(string.Concat(wide.Select(q => $"<w:gridCol w:w=\"{q}\"/>"))).Append("</w:tblGrid>");
                    Line(p.Head, true); foreach (var r in p.Rows!) Line(r, false); b.Append("</w:tbl>").Append(Para("Normal", "", "<w:spacing w:before=\"0\" w:after=\"120\"/>"));
                    void Line(string[] r, bool head)
                    {
                        b.Append("<w:tr><w:trPr><w:cantSplit/>").Append(head ? "<w:tblHeader/>" : "").Append("</w:trPr>");
                        for (int c = 0; c < n; c++) b.Append($"<w:tc><w:tcPr><w:tcW w:w=\"{wide[c]}\" w:type=\"dxa\"/></w:tcPr>").Append(Para("Cell", Run(c < r.Length ? r[c] : "", (head ? "<w:b/>" : "") + font), $"<w:rPr>{font}</w:rPr>")).Append("</w:tc>"); b.Append("</w:tr>");
                    }
                }

                Put("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"png\" ContentType=\"image/png\"/>"
                    + string.Concat(new[] { ("document", "document.main"), ("styles", "styles"), ("numbering", "numbering"), ("footer1", "footer"), ("settings", "settings") }.Select(q => $"<Override PartName=\"/word/{q.Item1}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.{q.Item2}+xml\"/>")) + "</Types>");
                Put("_rels/.rels", $"<Relationships xmlns=\"{Pack}\"><Relationship Id=\"rId1\" Type=\"{R}/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
                Put("word/_rels/document.xml.rels", $"<Relationships xmlns=\"{Pack}\"><Relationship Id=\"styles\" Type=\"{R}/styles\" Target=\"styles.xml\"/><Relationship Id=\"numbers\" Type=\"{R}/numbering\" Target=\"numbering.xml\"/><Relationship Id=\"settings\" Type=\"{R}/settings\" Target=\"settings.xml\"/><Relationship Id=\"foot\" Type=\"{R}/footer\" Target=\"footer1.xml\"/>" + string.Concat(Enumerable.Range(1, figure).Select(i => $"<Relationship Id=\"fig{i}\" Type=\"{R}/image\" Target=\"media/figure{i}.png\"/>")) + "</Relationships>");
                // Without this, Word opens the file in compatibility mode.
                Put("word/settings.xml", $"<w:settings xmlns:w=\"{W}\"><w:compat><w:compatSetting w:name=\"compatibilityMode\" w:uri=\"http://schemas.microsoft.com/office/word\" w:val=\"15\"/></w:compat></w:settings>");
                Put("word/footer1.xml", $"<w:ftr xmlns:w=\"{W}\"><w:p><w:pPr><w:jc w:val=\"center\"/></w:pPr><w:r><w:rPr><w:sz w:val=\"16\"/></w:rPr><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:rPr><w:sz w:val=\"16\"/></w:rPr><w:instrText xml:space=\"preserve\"> PAGE </w:instrText></w:r><w:r><w:rPr><w:sz w:val=\"16\"/></w:rPr><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:rPr><w:sz w:val=\"16\"/></w:rPr><w:t>1</w:t></w:r><w:r><w:rPr><w:sz w:val=\"16\"/></w:rPr><w:fldChar w:fldCharType=\"end\"/></w:r></w:p></w:ftr>");
                Put("word/numbering.xml", $"<w:numbering xmlns:w=\"{W}\"><w:abstractNum w:abstractNumId=\"0\"><w:multiLevelType w:val=\"hybridMultilevel\"/><w:lvl w:ilvl=\"0\"><w:start w:val=\"1\"/><w:numFmt w:val=\"bullet\"/><w:lvlText w:val=\"•\"/><w:lvlJc w:val=\"left\"/><w:pPr><w:ind w:left=\"360\" w:hanging=\"240\"/></w:pPr></w:lvl></w:abstractNum><w:num w:numId=\"1\"><w:abstractNumId w:val=\"0\"/></w:num></w:numbering>");
                static string Style(string id, string name, string para, string run, bool normal = false) => $"<w:style w:type=\"paragraph\" w:styleId=\"{id}\"{(normal ? " w:default=\"1\"" : "")}><w:name w:val=\"{name}\"/>{(normal ? "" : "<w:basedOn w:val=\"Normal\"/>")}<w:qFormat/><w:pPr>{para}</w:pPr><w:rPr>{run}</w:rPr></w:style>";
                static string Size(int q) => $"<w:sz w:val=\"{q}\"/><w:szCs w:val=\"{q}\"/>";
                Put("word/styles.xml", $"<w:styles xmlns:w=\"{W}\"><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\" w:eastAsia=\"Calibri\" w:cs=\"Calibri\"/>{Size(21)}<w:lang w:val=\"en-GB\"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after=\"120\" w:line=\"264\" w:lineRule=\"auto\"/></w:pPr></w:pPrDefault></w:docDefaults>"
                    + Style("Normal", "Normal", "", "", true) + Style("Title", "Title", "<w:spacing w:after=\"60\"/>", "<w:b/>" + Size(44)) + Style("Subtitle", "Subtitle", "<w:spacing w:after=\"240\"/>", "<w:color w:val=\"595959\"/>" + Size(20))
                    + Style("Heading1", "heading 1", "<w:keepNext/><w:spacing w:before=\"360\" w:after=\"120\"/><w:outlineLvl w:val=\"0\"/>", "<w:b/>" + Size(30)) + Style("Heading2", "heading 2", "<w:keepNext/><w:spacing w:before=\"240\" w:after=\"80\"/><w:outlineLvl w:val=\"1\"/>", "<w:b/>" + Size(24))
                    + Style("Caption", "caption", "<w:spacing w:before=\"160\" w:after=\"80\"/>", Size(19)) + Style("Picture", "Picture", "<w:keepNext/><w:spacing w:before=\"160\" w:after=\"0\" w:line=\"240\" w:lineRule=\"auto\"/>", "")
                    + Style("Cell", "Table Cell", "<w:spacing w:before=\"20\" w:after=\"20\" w:line=\"240\" w:lineRule=\"auto\"/>", "") + Style("ListBullet", "List Bullet", "<w:numPr><w:numId w:val=\"1\"/></w:numPr><w:spacing w:after=\"60\"/>", "")
                    + Style("Quote", "Quote", "<w:pBdr><w:left w:val=\"single\" w:sz=\"18\" w:space=\"8\" w:color=\"1B64BE\"/></w:pBdr><w:ind w:left=\"240\"/>", "") + "</w:styles>");
            }
            Files.Replace(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        static string Section(bool flat) => $"<w:sectPr><w:footerReference w:type=\"default\" r:id=\"foot\"/><w:type w:val=\"nextPage\"/>{(flat ? "<w:pgSz w:w=\"16838\" w:h=\"11906\" w:orient=\"landscape\"/><w:pgMar w:top=\"850\" w:right=\"720\" w:bottom=\"850\" w:left=\"720\" w:header=\"400\" w:footer=\"400\" w:gutter=\"0\"/>" : "<w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1134\" w:header=\"500\" w:footer=\"500\" w:gutter=\"0\"/>")}</w:sectPr>";
    }
}

/// <summary>Turns report.html into a PDF with the browser that is part of Windows (Edge), or with Chrome. Nothing is sent anywhere.</summary>
public static class Pdf
{
    static string? Browser()
    {
        var places = new List<string?>();
        foreach (string exe in new[] { "msedge.exe", "chrome.exe" })
        {
            if (OperatingSystem.IsWindows()) foreach (string root in new[] { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE" }) places.Add(Registry.GetValue($@"{root}\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}", "", null) as string);
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }) places.Add(Path.Combine(Environment.GetFolderPath(folder), exe[0] == 'm' ? @"Microsoft\Edge\Application" : @"Google\Chrome\Application", exe));
        }
        return places.Select(p => p?.Trim('"')).FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));
    }

    public static void Write(string html, string file, CancellationToken stop = default)
    {
        const string instead = "Open the report instead, press Ctrl+P and choose Save as PDF.";
        string app = Browser() ?? throw new InvalidOperationException("Neither Microsoft Edge nor Chrome was found, and one of them is needed to make the PDF. " + instead);
        string work = Path.Combine(Path.GetTempPath(), "ParafacStudio_" + Guid.NewGuid().ToString("N")), made = Path.Combine(work, "report.pdf"); Directory.CreateDirectory(work);
        try
        {
            var start = new ProcessStartInfo(app) { UseShellExecute = false, CreateNoWindow = true };
            foreach (string a in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-sync", "--disable-background-networking", "--no-pdf-header-footer", "--user-data-dir=" + Path.Combine(work, "profile"), "--print-to-pdf=" + made, new Uri(html).AbsoluteUri }) start.ArgumentList.Add(a);
            using var p = Process.Start(start) ?? throw new InvalidOperationException("The browser could not be started. " + instead);
            var end = Stopwatch.StartNew(); while (!p.WaitForExit(100)) if (stop.IsCancellationRequested || end.Elapsed.TotalSeconds > 120) { p.Kill(true); p.WaitForExit(5000); break; }
            stop.ThrowIfCancellationRequested();
            // Edge can hand over to a second process, so the file may arrive a moment later.
            for (int i = 0; i < 50 && !Complete(made); i++) { stop.ThrowIfCancellationRequested(); Thread.Sleep(100); }
            if (!Complete(made)) throw new InvalidOperationException("The browser did not make the PDF. " + instead);
            Files.Replace(made, file);
        }
        finally { for (int i = 0; i < 10 && Directory.Exists(work); i++) try { Directory.Delete(work, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(200); } }

        static bool Complete(string f)
        {
            try { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read); if (s.Length < 1000) return false; s.Seek(-32, SeekOrigin.End); var tail = new byte[32]; s.ReadExactly(tail); return Encoding.ASCII.GetString(tail).Contains("%%EOF"); }
            catch (IOException) { return false; }
        }
    }
}

static class Files
{
    /// <summary>Put a finished file in its place. An open PDF or Word window locks the old one, and that needs a clear message.</summary>
    public static void Replace(string from, string to)
    {
        try { File.Move(from, to, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException($"{Path.GetFileName(to)} could not be written. It is probably open in another program. Close it there and try again.", e); }
    }
}
