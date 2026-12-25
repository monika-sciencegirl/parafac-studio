namespace ParafacStudio.Core;

public sealed record Advice(int? Recommended, string Strength, List<string> Reasons);

/// <summary>The rules that turn test results into plain advice. Every rule is visible here, so it can be checked and changed.</summary>
public static class Advisor
{
    public static Advice Choose(List<ModelResult> models, Settings o)
    {
        var why = new List<string>();
        var ranked = models.OrderByDescending(m => m.R).ToList();
        bool canSplit = models.Any(m => m.Splits.Count > 0);

        // A model is sound when it converged, repeats in split halves, has no twin components, and explains clearly more than the one before.
        bool Core(ModelResult m) => !o.RequireCore || m.CoreConsistency >= o.MinCoreConsistency;
        bool Clean(ModelResult m) => m.Fit.Converged && m.MaxSimilarity < o.MaxTwinSimilarity && Core(m) && Validation.Needles(m.Fit).Length == 0;
        bool Useful(ModelResult m) => double.IsNaN(m.Gain) || m.Gain >= o.MinGain;

        if (canSplit)
        {
            var strong = ranked.FirstOrDefault(m => m.SplitsPassed == 3 && Clean(m) && Useful(m));
            var part = ranked.FirstOrDefault(m => m.SplitsPassed < 3 && m.SplitsPassed >= o.MinSplitsPassed && Clean(m) && Useful(m));
            var pick = strong ?? part;
            if (pick == null)
            {
                why.Add($"No number of components met all the rules: at least {o.MinSplitsPassed} of 3 split-half tests{(o.RequireCore ? $", core consistency of {o.MinCoreConsistency:0} % or more" : "")}, no twin components, no needle-shaped components, and a clear gain in fit. The model should not be interpreted yet.");
                why.Add("Usual causes: too few samples, outliers, leftover scatter, or a wavelength range with much noise.");
                return new(null, "None", why);
            }
            why.Add($"{pick.R} components is the largest model that repeats in {pick.SplitsPassed} of 3 split-half tests.");
            if (!double.IsNaN(pick.Gain)) why.Add($"Going from {pick.R - 1} to {pick.R} components removes {pick.Gain:0} % of the variation that was still unexplained.");
            var next = models.FirstOrDefault(m => m.R == pick.R + 1);
            if (next != null) why.Add($"{next.R} components " + (next.SplitsPassed < Math.Max(o.MinSplitsPassed, pick.SplitsPassed) ? $"repeats in only {next.SplitsPassed} of 3 split-half tests." :
                !next.Fit.Converged ? "did not converge." : next.MaxSimilarity >= o.MaxTwinSimilarity ? "contains two components that are almost the same." : Validation.Needles(next.Fit).Length > 0 ? "contains a needle-shaped component, which is an artefact." : !Core(next) ? $"has a core consistency of only {Math.Max(0, next.CoreConsistency):0} %." : $"removes only {next.Gain:0} % of the remaining variation."));
            else why.Add($"{pick.R} is also the highest number that was tried. Try more components before you decide.");
            if (part != null && strong != null && part.R > strong.R) why.Add($"{part.R} components passed {part.SplitsPassed} of 3 tests. It may be right with more samples, so look at it too.");
            if (pick.CoreConsistency < o.MinCoreConsistency) why.Add($"Core consistency is low ({pick.CoreConsistency:0} %). For natural organic matter this is common with 4 or more components, so it is a caution and not a rejection. Look closely at the component spectra.");
            if (pick.Leverage.Length < 20) why.Add($"With only {pick.Leverage.Length} samples the support cannot be called strong. Aim for 20 or more.");
            bool firm = strong != null && pick.CoreConsistency >= o.MinCoreConsistency && next != null && pick.Leverage.Length >= 20;
            return new(pick.R, firm ? "Strong" : "Moderate", why);
        }

        var best = ranked.FirstOrDefault(m => Clean(m) && Useful(m) && m.CoreConsistency >= 60);
        why.Add("There are too few samples for split-half validation, so this choice rests on core consistency and fit only.");
        if (best == null) return new(null, "None", why);
        why.Add($"{best.R} components is the largest model with core consistency of 60 % or more ({best.CoreConsistency:0} %).");
        return new(best.R, "Tentative", why);
    }

    /// <summary>The usual reading of a peak position. It is a region name and not a chemical identification.</summary>
    public static string PeakRegion(double ex, double em) => (ex, em) switch
    {
        ( <= 285, < 322) => "Tyrosine-like (peak B region)",
        ( <= 300, < 365) => "Tryptophan-like (peak T region)",
        ( <= 272, >= 365 and <= 480) => "Humic-like, UV-excited (peak A region)",
        ( > 272 and <= 325, >= 365 and <= 425) => "Marine or microbial humic-like (peak M region)",
        ( > 325 and <= 370, >= 400 and <= 480) => "Terrestrial humic-like (peak C region)",
        (_, > 480) => "Long-wavelength humic-like, often terrestrial or soil-derived",
        _ => "Outside the classic peak regions"
    };
}
