using System.Globalization;
using System.Text;

namespace ParafacStudio.Core;

public sealed record LibraryModel(string File, string Name, string Reference, string Doi, double[] Ex, double[] Em, double[,] ExLoad, double[,] EmLoad);

public sealed record LibraryMatch(int Component, LibraryModel Model, int LibraryComponent, double ExTcc, double EmTcc, double Overlap)
{
    /// <summary>OpenFluor's published rule: the product of both similarities.</summary>
    public double Score => ExTcc * EmTcc;
}

/// <summary>Reads, writes and searches models in the OpenFluor text layout.</summary>
public static class SpectralLibrary
{
    public static List<LibraryModel> Load(string folder, Action<string>? log = null)
    {
        var list = new List<LibraryModel>();
        if (!Directory.Exists(folder)) return list;
        foreach (var f in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
        {
            if (Path.GetExtension(f).ToLowerInvariant() is not (".txt" or ".csv" or ".tsv") || Path.GetFileName(f).Equals("README.txt", StringComparison.OrdinalIgnoreCase)) continue;
            try { if (Read(f) is { } m) list.Add(m); else log?.Invoke($"Library file {Path.GetFileName(f)} has no Ex and Em lines, so it was skipped."); }
            catch (Exception e) { log?.Invoke($"Library file {Path.GetFileName(f)} could not be read ({e.Message})."); }
        }
        return list;
    }

    public static LibraryModel? Read(string file)
    {
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        List<double[]> ex = [], em = [];
        foreach (var line in File.ReadLines(file))
        {
            var c = line.Split(line.Contains('\t') ? '\t' : line.Contains(';') ? ';' : ',').Select(s => s.Trim().Trim('"')).ToArray();
            if (c.Length < 2 || line.StartsWith('#')) continue;
            bool isEx = c[0].Equals("Ex", StringComparison.OrdinalIgnoreCase), isEm = c[0].Equals("Em", StringComparison.OrdinalIgnoreCase);
            if (isEx || isEm)
            {
                var v = c.Skip(1).Where(s => s != "").Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                if (v.Length >= 2) (isEx ? ex : em).Add(v);
            }
            else meta.TryAdd(c[0], string.Join(", ", c.Skip(1)));
        }
        if (ex.Count < 5 || em.Count < 5) return null;
        ex = [.. ex.OrderBy(v => v[0])]; em = [.. em.OrderBy(v => v[0])];
        int r = Math.Min(ex.Min(v => v.Length), em.Min(v => v.Length)) - 1;
        double[,] M(List<double[]> s) { var m = new double[s.Count, r]; for (int i = 0; i < s.Count; i++) for (int f = 0; f < r; f++) m[i, f] = s[i][f + 1]; return m; }
        string Get(string k) => meta.TryGetValue(k, out var v) && v != "?" ? v : "";
        return new LibraryModel(file, Get("name") is { Length: > 0 } n ? n : Path.GetFileNameWithoutExtension(file), Get("reference"), Get("doi"),
            [.. ex.Select(v => v[0])], [.. em.Select(v => v[0])], M(ex), M(em));
    }

    /// <summary>Compare each component with each library component, over the wavelengths they share.</summary>
    public static List<LibraryMatch> Search(List<LibraryModel> library, Tensor t, Fit fit, double threshold)
    {
        var hits = new List<LibraryMatch>();
        for (int f = 0; f < fit.R; f++)
            foreach (var m in library)
                for (int g = 0; g < m.ExLoad.GetLength(1); g++)
                {
                    var (x, ox) = Compare(t.Ex, Grid.Column(fit.C, f), m.Ex, Grid.Column(m.ExLoad, g));
                    var (e, oe) = Compare(t.Em, Grid.Column(fit.B, f), m.Em, Grid.Column(m.EmLoad, g));
                    // Little overlap makes almost any two curves look alike, so such pairs are left out.
                    if (x * e >= threshold && ox >= 0.6 && oe >= 0.6) hits.Add(new LibraryMatch(f, m, g, x, e, Math.Min(ox, oe)));
                }
        return [.. hits.OrderBy(h => h.Component).ThenByDescending(h => h.Score)];

        static (double, double) Compare(double[] wl, double[] v, double[] lw, double[] lv)
        {
            var s = new Spectrum("", lw, lv); List<double> a = [], b = [];
            for (int i = 0; i < wl.Length; i++) { double q = s.At(wl[i]); if (double.IsFinite(q)) { a.Add(v[i]); b.Add(q); } }
            return a.Count < 5 ? (0, 0) : (Validation.Tcc([.. a], [.. b]), (double)a.Count / wl.Length);
        }
    }

    /// <summary>Write the model as a text file for upload to openfluor.org. Fields with ? are for the author to fill in.</summary>
    public static void Write(string file, Tensor t, ModelResult m, string unit, string preprocess, string validation)
    {
        var s = new StringBuilder("#\n# Fluorescence Model\n#\n");
        foreach (var (k, v) in new[] { ("name", "?"), ("creator", "?"), ("email", "?"), ("doi", "?"), ("reference", "?"), ("unit", unit), ("toolbox", "PARAFAC Studio"),
            ("date", DateTime.Now.ToString("yyyy-MM-dd")), ("fluorometer", "?"), ("nSample", t.I.ToString()), ("constraints", "non-negativity"), ("validation", validation),
            ("methods", "PARAFAC-ALS"), ("preprocess", preprocess), ("sources", "?"), ("ecozones", "?"), ("description", "?") }) s.Append(k).Append('\t').Append(v).Append('\n');
        s.Append("#\n# Excitation/Emission (Ex, Em), wavelength (nm), component[n] (intensity)\n#\n");
        void Part(string tag, double[] wl, double[,] l)
        {
            double[] top = [.. Enumerable.Range(0, m.R).Select(f => Grid.Column(l, f).Max())];
            for (int i = 0; i < wl.Length; i++) s.Append(tag).Append('\t').Append(wl[i].ToString(CultureInfo.InvariantCulture)).Append('\t')
                .AppendJoin('\t', Enumerable.Range(0, m.R).Select(f => (l[i, f] / top[f]).ToString("0.######", CultureInfo.InvariantCulture))).Append('\n');
        }
        Part("Ex", t.Ex, m.Fit.C); Part("Em", t.Em, m.Fit.B);
        File.WriteAllText(file, s.ToString());
    }
}
