using System.Globalization;
using System.Text;

namespace ParafacStudio.Core;

/// <summary>Makes a simulated project with a known answer (4 components). For learning and for testing the app.</summary>
public static class DemoData
{
    public static readonly (double Ex, double Em)[] Truth = [(340, 440), (260, 480), (310, 400), (276, 340)];

    static double G(double x, double m, double s) => Math.Exp(-0.5 * Math.Pow((x - m) / s, 2));
    static double ExShape(int f, double x) => f switch
    {
        0 => G(x, 340, 32) + 0.7 * G(x, 245, 14), 1 => G(x, 260, 18) + 0.35 * G(x, 380, 34), 2 => G(x, 310, 22) + 0.5 * G(x, 240, 12), _ => G(x, 276, 11) + 0.5 * G(x, 230, 9)
    };
    static double EmShape(int f, double m) => f switch { 0 => G(m, 440, 38), 1 => G(m, 480, 46), 2 => G(m, 400, 28), _ => G(m, 340, 20) };

    /// <returns>True amounts, samples x components, in Raman units.</returns>
    public static double[,] Create(string root, int samples = 32)
    {
        Project.Create(root); var rnd = new Random(7);
        double[] ex = [.. Enumerable.Range(0, 47).Select(i => 230.0 + 5 * i)], em = [.. Enumerable.Range(0, 85).Select(i => 280.0 + 4 * i)];
        var amount = new double[samples, 4];
        double[] raman = [5200, 4700];                                   // the lamp was a little weaker on day 2
        for (int day = 0; day < 2; day++)
        {
            string d = "Day" + (day + 1); foreach (var folder in new[] { "Samples", "Blanks", "Raman" }) Directory.CreateDirectory(Path.Combine(root, folder, d));
            Save(Path.Combine(root, "Blanks", d, "milliQ.csv"), (x, m) => Water(x, m, day));
            var s = new StringBuilder("Wavelength,Intensity\n"); for (double m = 365; m <= 450; m++) s.Append(F(m)).Append(',').Append(F(Water(350, m, day))).Append('\n');
            File.WriteAllText(Path.Combine(root, "Raman", d, "raman350.csv"), s.ToString());
        }
        var abs = new StringBuilder("Wavelength"); var strength = new double[samples];
        for (int i = 0; i < samples; i++)
        {
            int day = i < samples / 2 ? 0 : 1; string name = $"S{i + 1:00}"; double level = 0.4 + 1.2 * rnd.NextDouble();
            for (int f = 0; f < 4; f++) amount[i, f] = level * (0.15 + rnd.NextDouble()) * (f == 3 ? (day == 0 ? 0.5 : 1.1) : 1);
            strength[i] = 0.05 + 0.10 * level; abs.Append(',').Append(name); int row = i;
            Save(Path.Combine(root, "Samples", "Day" + (day + 1), name + ".csv"), (x, m) =>
            {
                double v = 0; for (int f = 0; f < 4; f++) v += amount[row, f] * ExShape(f, x) * EmShape(f, m);
                v *= raman[day] * Math.Pow(10, -(A(row, x) + A(row, m)) / 2);
                return v + 1.15 * Water(x, m, day);                       // scatter in samples is stronger than in water
            });
        }
        abs.Append('\n');
        for (double w = 230; w <= 700; w++) { abs.Append(F(w)); for (int i = 0; i < samples; i++) abs.Append(',').Append(F(A(i, w))); abs.Append('\n'); }
        File.WriteAllText(Path.Combine(root, "Absorbance", "absorbance_all.csv"), abs.ToString());
        return amount;

        double A(int i, double w) => strength[i] * Math.Exp(-0.016 * (w - 254));
        double Water(double x, double m, int day)
        {
            double r = 1 / (1 / x - 0.00034), size = raman[day] / 20.05;   // peak height that gives this area
            return size * Math.Pow(350 / x, 4) * G(m, r, 8) + 40 * size * G(m, x, 5) + 6 * size * G(m, 2 * x, 6) + 0.15 * size * G(m, 2 * r, 9);
        }
        void Save(string file, Func<double, double, double> f)
        {
            var s = new StringBuilder("Em/Ex"); foreach (double x in ex) s.Append(',').Append(F(x)); s.Append('\n');
            foreach (double m in em) { s.Append(F(m)); foreach (double x in ex) { double v = f(x, m); v += (4 + 0.01 * v) * Noise(); s.Append(',').Append(F(v)); } s.Append('\n'); }
            File.WriteAllText(file, s.ToString());
        }
        double Noise() => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
        static string F(double v) => v.ToString("G6", CultureInfo.InvariantCulture);
    }

    /// <summary>True spectra on the grid of a tensor, for comparison.</summary>
    public static Fit TrueSpectra(Tensor t)
    {
        double[,] b = new double[t.J, 4], c = new double[t.K, 4];
        for (int f = 0; f < 4; f++) { for (int j = 0; j < t.J; j++) b[j, f] = EmShape(f, t.Em[j]); for (int k = 0; k < t.K; k++) c[k, f] = ExShape(f, t.Ex[k]); }
        return new Fit { R = 4, B = b, C = c };
    }
}
