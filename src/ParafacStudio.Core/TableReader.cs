using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace ParafacStudio.Core;

/// <summary>A raw table of text cells.</summary>
public sealed record Table(string Path, string Sheet, List<string[]> Rows);

public enum TableShape { Unknown, Eem, SingleSpectrum, ManySpectra }

/// <summary>Reads .csv, .txt, .dat, .tsv and .xlsx without any outside library.</summary>
public static class TableReader
{
    public static readonly string[] Extensions = [".csv", ".txt", ".dat", ".tsv", ".xlsx"];

    public static List<Table> Read(string path)
    {
        string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".xlsx") return ReadXlsx(path);
        if (ext == ".xls") throw new InvalidDataException("Old .xls format. Open it in Excel and save as .xlsx or .csv.");
        return [new Table(path, "", ReadText(path))];
    }

    static List<string[]> ReadText(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(fs);
        var lines = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        while (lines.Count > 0 && lines[^1].Trim() == "") lines.RemoveAt(lines.Count - 1);
        if (lines.Count == 0) return [];
        // The delimiter is judged on the later lines, because instruments often write a text preamble first.
        var probe = lines.Skip(lines.Count / 2).Where(l => l.Trim() != "").Take(20).ToList();
        char delim = probe.All(l => l.Contains('\t')) ? '\t' : probe.All(l => l.Contains(';')) ? ';'
                   : probe.All(l => l.Contains(',')) ? ',' : ' ';
        return [.. lines.Select(l =>
        {
            var cells = delim == ' ' ? l.Split(' ', StringSplitOptions.RemoveEmptyEntries) : l.Split(delim);
            return cells.Select(c =>
            {
                c = c.Trim().Trim('"').Trim();
                // European decimal comma: 1,234 becomes 1.234 when the comma is not the delimiter.
                return delim != ',' && c.Count(x => x == ',') == 1 && !c.Contains('.') ? c.Replace(',', '.') : c;
            }).ToArray();
        })];
    }

    static List<Table> ReadXlsx(string path)
    {
        XNamespace m = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
        XDocument? Load(string name)
        {
            var e = zip.GetEntry(name);
            if (e == null) return null;
            using var s = e.Open();
            return XDocument.Load(s);
        }
        var shared = Load("xl/sharedStrings.xml")?.Root!.Elements(m + "si")
            .Select(si => string.Concat(si.Descendants(m + "t").Select(t => t.Value))).ToList() ?? [];
        var rels = Load("xl/_rels/workbook.xml.rels")!.Root!.Elements()
            .ToDictionary(e => (string)e.Attribute("Id")!, e => (string)e.Attribute("Target")!);
        var sheets = Load("xl/workbook.xml")!.Root!.Element(m + "sheets")!.Elements(m + "sheet").ToList();
        var tables = new List<Table>();
        foreach (var sheet in sheets)
        {
            string target = rels[(string)sheet.Attribute(r + "id")!];
            var doc = Load(target.StartsWith('/') ? target[1..] : "xl/" + target);
            if (doc?.Root?.Element(m + "sheetData") is not { } data) continue;
            var rows = new List<string[]>();
            foreach (var row in data.Elements(m + "row"))
            {
                var cells = new List<string>();
                foreach (var c in row.Elements(m + "c"))
                {
                    int col = ColumnIndex((string?)c.Attribute("r")) ?? cells.Count;
                    while (cells.Count < col) cells.Add("");
                    string v = (string?)c.Element(m + "v") ?? "";
                    string type = (string?)c.Attribute("t") ?? "";
                    if (type == "s" && int.TryParse(v, out int id) && id < shared.Count) v = shared[id];
                    if (type == "inlineStr") v = string.Concat(c.Descendants(m + "t").Select(t => t.Value));
                    cells.Add(v.Trim());
                }
                rows.Add([.. cells]);
            }
            if (rows.Count > 0) tables.Add(new Table(path, sheets.Count == 1 ? "" : (string)sheet.Attribute("name")!, rows));
        }
        return tables;

        static int? ColumnIndex(string? cellRef)
        {
            if (cellRef == null) return null;
            int n = 0;
            foreach (char ch in cellRef.TakeWhile(char.IsLetter)) n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
            return n - 1;
        }
    }

    public static bool Num(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    static bool IsWavelength(string s, out double v)
    {
        if (Num(s, out v)) return v is >= 180 and <= 1100;
        // Accept labels such as "250 nm", "EX_250.0/0.0" or "INT(250.0)"
        string digits = new([.. s.SkipWhile(c => !char.IsDigit(c)).TakeWhile(c => char.IsDigit(c) || c == '.')]);
        return s.Length <= 20 && (s.Contains("nm", StringComparison.OrdinalIgnoreCase) || s.StartsWith("ex", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("em", StringComparison.OrdinalIgnoreCase) || s.StartsWith("int(", StringComparison.OrdinalIgnoreCase)) && Num(digits, out v) && v is >= 180 and <= 1100;
    }

    static bool Monotone(List<double> a) => a.Count > 1 &&
        (a.Zip(a.Skip(1)).All(p => p.Second > p.First) || a.Zip(a.Skip(1)).All(p => p.Second < p.First));

    /// <summary>Recognise the table from its numbers alone.</summary>
    public static TableShape Shape(Table t)
    {
        if (FindEemHeader(t, out _, out _)) return TableShape.Eem;
        var rows = SpectrumRows(t, out _);
        if (rows.Count < 5) return TableShape.Unknown;
        return rows[0].Length == 2 ? TableShape.SingleSpectrum : TableShape.ManySpectra;
    }

    static bool FindEemHeader(Table t, out int headerRow, out List<double> top)
    {
        for (headerRow = 0; headerRow < Math.Min(t.Rows.Count - 4, 80); headerRow++)
        {
            top = [];
            foreach (var c in t.Rows[headerRow].Skip(1)) if (IsWavelength(c, out double w)) top.Add(w); else break;
            if (top.Count < 5 || !Monotone(top)) continue;
            var side = new List<double>();
            foreach (var row in t.Rows.Skip(headerRow + 1))
            {
                if (row.Length < 2) { if (side.Count > 0) break; else continue; }
                if (IsWavelength(row[0], out double w)) side.Add(w); else if (side.Count > 0) break;
            }
            if (side.Count >= 4 && Monotone(side)) return true;
        }
        headerRow = -1; top = [];
        return false;
    }

    /// <summary>Read an EEM. Emission may be in rows or in columns; the reader works out which.</summary>
    public static Eem ToEem(Table t, string name)
    {
        if (!FindEemHeader(t, out int h, out var top)) throw new InvalidDataException("No excitation-emission grid was found in this file.");
        var side = new List<double>(); var body = new List<double[]>();
        foreach (var row in t.Rows.Skip(h + 1))
        {
            if (row.Length < 2 || !IsWavelength(row[0], out double w)) { if (side.Count > 0) break; else continue; }
            var v = new double[top.Count];
            for (int c = 0; c < top.Count; c++) v[c] = c + 1 < row.Length && Num(row[c + 1], out double x) && double.IsFinite(x) ? x : double.NaN;
            side.Add(w); body.Add(v);
        }
        // Emission always reaches longer wavelengths than excitation.
        bool emInRows = side.Max() >= top.Max();
        double[] em = emInRows ? [.. side] : [.. top], ex = emInRows ? [.. top] : [.. side];
        int[] oj = [.. Enumerable.Range(0, em.Length).OrderBy(i => em[i])], ok = [.. Enumerable.Range(0, ex.Length).OrderBy(i => ex[i])];
        var f = new double[em.Length, ex.Length];
        for (int j = 0; j < em.Length; j++)
            for (int k = 0; k < ex.Length; k++) f[j, k] = emInRows ? body[oj[j]][ok[k]] : body[ok[k]][oj[j]];
        return new Eem { Name = name, Ex = [.. ok.Select(i => ex[i])], Em = [.. oj.Select(i => em[i])], F = f };
    }

    /// <summary>Rows of numbers behind a wavelength. A cell that is empty or not a number becomes a gap, and does not end the table.</summary>
    static List<double[]> SpectrumRows(Table t, out string[] header)
    {
        header = [];
        var rows = new List<double[]>();
        foreach (var raw in t.Rows)
        {
            var row = raw.Reverse().SkipWhile(c => c == "").Reverse().ToArray();
            if (row.Length == 0) { if (rows.Count == 0) continue; else break; }
            var nums = new double[row.Length]; int good = 0;
            bool ok = IsWavelength(row[0], out nums[0]);
            for (int c = 1; c < row.Length; c++) if (Num(row[c], out nums[c]) && double.IsFinite(nums[c])) good++; else nums[c] = double.NaN;
            if (ok && (good > 0 || rows.Count > 0)) rows.Add(nums);
            else if (rows.Count == 0) header = row; else break;
        }
        while (rows.Count > 0 && rows[^1].Skip(1).All(double.IsNaN)) rows.RemoveAt(rows.Count - 1);
        int wide = rows.Count == 0 ? 0 : rows.Max(r => r.Length); rows = [.. rows.Select(r => r.Length == wide ? r : [.. r, .. Enumerable.Repeat(double.NaN, wide - r.Length)])];
        return Monotone([.. rows.Select(r => r[0])]) ? rows : [];
    }

    /// <summary>Read spectra: the first column is wavelength, then one column per spectrum.</summary>
    public static List<Spectrum> ToSpectra(Table t, string name)
    {
        var rows = SpectrumRows(t, out var header);
        if (rows.Count < 5) throw new InvalidDataException("No spectrum was found. Expected wavelength in column 1 and values in column 2.");
        rows = [.. rows.OrderBy(r => r[0])];
        int n = rows[0].Length - 1; string[] names = header;
        var used = Enumerable.Range(1, n).Select(c => (c, Good: rows.Where(r => double.IsFinite(r[c])).ToList())).Where(q => q.Good.Count >= 5).ToList();
        if (used.Count == 0) throw new InvalidDataException("The spectra hold too few numbers.");
        return [.. used.Select(q => new Spectrum(
            n == 1 ? name : names.Length > q.c && names[q.c] != "" ? names[q.c] : name + "_" + q.c, [.. q.Good.Select(r => r[0])], [.. q.Good.Select(r => r[q.c])]))];
    }
}
