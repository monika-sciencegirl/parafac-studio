"""Puts the fits of PARAFAC Studio, Python, R and MATLAB next to each other, and next to the true answer.

  python compare.py <demo folder> <output folder>      writes results.md and figure.svg into the output folder
"""
import glob, os, sys
import numpy as np, pandas as pd
from fit_python import match, tcc

demo, out = sys.argv[1:3]; run = glob.glob(demo + "/Results/*components")[-1]
def read(f, **k): return pd.read_csv(f, index_col=0, encoding="utf-8-sig", **k)
app = read(run + "/emission_loadings.csv"), read(run + "/excitation_loadings.csv"), read(run + "/fmax.csv").filter(regex="^C\\d+ Fmax$")
true = tuple(read(f"{out}/truth_{q}.csv") for q in ("em", "ex", "fmax"))
tools = {"python": "Python, TensorLy", "r": "R, multiway / staRdom", "matlab": "MATLAB, drEEM"}
def load(t, d): return tuple(read(f"{out}/{t}_{d}_{q}.csv") for q in ("em", "ex", "fmax"))

def against(m, ref):
    """Lowest similarity of the spectra, mean difference of Fmax in % and lowest correlation of Fmax."""
    (b, c, f), (b0, c0, f0) = m, ref; em, ex = b0.index.intersection(b.index), c0.index.intersection(c.index)
    assert len(em) == len(b) and len(ex) == len(c) and len(f) == len(f0) == 32, "the grids differ"
    o, e, x = match(b.loc[em].values, c.loc[ex].values, b0.loc[em].values, c0.loc[ex].values); f, f0 = f.values[:, o], f0.values
    return x.min(), e.min(), 100 * np.mean(abs(f / f0 - 1)), min(np.corrcoef(f[:, i], f0[:, i])[0, 1] for i in range(4))

def visible(m):
    """Lowest excitation similarity to the truth, only where at least 10 % of the component's highest emission is outside the removed scatter."""
    b, c, _ = m; t, u = true[0].loc[b.index].values, true[1].loc[c.index].values; o = match(b.values, c.values, t, u)[0]
    see = ((b.index.values[:, None, None] >= c.index.values[None, :, None] + 15) * (t / t.max(0))[:, None]).max(0) >= .1
    return min(tcc(c.values[see[:, i]][:, [o[i]]], u[see[:, i]][:, [i]])[0, 0] for i in range(4))

def likeness(m, ref): x, e, diff, corr = against(m, ref); return f"{x:.5f}", f"{e:.5f}", f"{diff:.2f} %", f"{corr:.6f}"

def peaks(m):
    b, c, _ = m; o = match(b.values, c.values, true[0].loc[b.index].values, true[1].loc[c.index].values)[0]
    return [f"{c.index[c.values[:, i].argmax()]:.0f} / {b.index[b.values[:, i].argmax()]:.0f}" for i in o]

models = {("app", "app"): app}
for t in tools:
    for d in ("app", "raw"): models[t, d] = load(t, d)
metric = pd.concat([pd.read_csv(f).assign(tool=t) for t in tools for f in glob.glob(f"{out}/{t}_metrics*.csv")]); split = pd.concat([pd.read_csv(f).assign(tool=t) for t in tools for f in glob.glob(f"{out}/{t}_splits*.csv")])
split["passed"] = split.passed.astype(str).str.lower() == "true"
d, e = pd.read_csv(run + "/diagnostics.csv", encoding="utf-8-sig"), pd.read_csv(run + "/model_errors.csv", encoding="utf-8-sig")
d = d[~d.SplitTest.str.contains("extra")]
own = d.groupby("Components").agg(explained=("Explained", "first"), core=("CoreConsistency", "first")).join(e.set_index("Components")[["RMSE", "MAE"]]).reset_index(); own.columns = ["components", "explained", "core", "rmse", "mae"]
metric = pd.concat([own.assign(tool="app", data="app"), metric]); split = pd.concat([pd.DataFrame(dict(tool="app", data="app", components=d.Components, test=d.SplitTest, min_ex=d.MinEx, min_em=d.MinEm, passed=d.Passed)), split])
label = lambda t, d="app": "PARAFAC Studio" if t == "app" else "R, " + ("multiway" if d == "app" else "staRdom") if t == "r" else tools[t]
core = lambda v: f"{v:.2f} %" if v > 0 else "below 0"
L = []; say = L.append
def table(head, rows): say("| " + " | ".join(head) + " |"); say("|" + "---|" * len(head)); [say("| " + " | ".join(r) + " |") for r in rows]; say("")
def metrics(d, r): return metric[(metric.data == d) & (metric.components == r)]
def passed(t, d, r): s = split[(split.tool == t) & (split.data == d) & (split.components == r)]; return f"{s.passed.sum()} of {len(s)}" if len(s) else "-"

say("### Test 1: the same corrected data, other PARAFAC software\n")
table(["4 components", "Explained", "Core consistency", "RMSE (R.U.)", "MAE (R.U.)", "Split-half passed"], [[label(q.tool), f"{q.explained:.4f} %", core(q.core), f"{q.rmse:.6f}", f"{q.mae:.6f}", passed(q.tool, "app", 4)] for q in metrics("app", 4).itertuples()])
table(["Compared with PARAFAC Studio", "Excitation spectra", "Emission spectra", "Fmax, mean difference", "Fmax, correlation"], [[label(t), *likeness(models[t, "app"], app)] for t in tools])
say("### Test 2: from the raw files, with the corrections of the other software\n")
table(["4 components", "Explained", "Core consistency", "RMSE (R.U.)", "Split-half passed"], [[label(q.tool, "raw"), f"{q.explained:.4f} %", core(q.core), f"{q.rmse:.6f}", passed(q.tool, "raw", 4)] for q in metrics("raw", 4).itertuples()])
table(["Compared with PARAFAC Studio", "Excitation spectra", "Emission spectra", "Fmax, mean difference", "Fmax, correlation"], [[label(t, "raw"), *likeness(models[t, "raw"], app)] for t in tools])
say("### Against the true answer\n")
rows = [("app", "app"), *((t, "raw") for t in tools)]
def full(t, d): x, e, diff, corr = likeness(models[t, d], true); return [label(t, d), x, f"{visible(models[t, d]):.5f}", e, diff, corr]
table(["Compared with the truth", "Excitation spectra", "Excitation, visible part", "Emission spectra", "Amounts, mean error", "Amounts, correlation"], [full(t, d) for t, d in rows])
table(["Peak, excitation / emission (nm)", "1", "2", "3", "4"], [["Truth", *peaks(true)], *([label(t, d), *peaks(models[t, d])] for t, d in [("app", "app"), *((t, "raw") for t in tools)])])
say("### How many components?\n")
table(["Components", *(f"{label(t)}" for t in ("app", *tools))], [[str(r), *(f"{m.explained.iloc[0]:.3f} %, core {core(m.core.iloc[0])}, split-half {passed(t, 'app', r)}" for t in ("app", *tools) for m in [metrics("app", r)[lambda q: q.tool == t]])] for r in range(2, 7)])
open(f"{out}/results.md", "w", encoding="utf-8").write("\n".join(L)); print("\n".join(L))

# ------------------------------------------------ figure: the spectra of all programs on top of the truth
W, H, color = 860, 330, ["#2f6f8f", "#c8702e", "#5b8c4a", "#8a5a9c"]; s = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" font-family="Segoe UI, Arial, sans-serif" font-size="12" role="img" aria-label="Spectra of the four components: the truth and the results of four programs">', f'<rect width="{W}" height="{H}" fill="#fff"/>']
for p, (q, name) in enumerate([(1, "Excitation (nm)"), (0, "Emission (nm)")]):
    x0, w, y0, h = 50 + p * 420, 370, 240, 200; lo, hi = app[q].index[0], app[q].index[-1]; X = lambda v: x0 + w * (v - lo) / (hi - lo); Y = lambda v: y0 - h * v
    s.append(f'<path d="M{x0} {y0 - h}V{y0}H{x0 + w}" fill="none" stroke="#555"/><text x="{x0 + w / 2}" y="{y0 + 36}" text-anchor="middle" fill="#222">{name}</text>')
    for v in range(int(lo), int(hi) + 1, 50): s.append(f'<path d="M{X(v):.1f} {y0}v5" stroke="#555"/><text x="{X(v):.1f}" y="{y0 + 18}" text-anchor="middle" fill="#444">{v}</text>')
    for v in (0, .5, 1): s.append(f'<text x="{x0 - 7}" y="{Y(v) + 4}" text-anchor="end" fill="#444">{v:g}</text>')
    truth = true[q].loc[app[q].index]
    for i in range(4): s.append('<polyline fill="none" stroke="%s" stroke-opacity=".3" stroke-width="7" points="%s"/>' % (color[i], " ".join(f"{X(a):.1f},{Y(b):.1f}" for a, b in zip(truth.index, truth.values[:, i] / truth.values[:, i].max()))))
    for n, (key, m) in enumerate((k, v) for k, v in models.items() if k[1] == "raw" or k[0] == "app"):
        o = match(m[0].values, m[1].values, true[0].loc[m[0].index].values, true[1].loc[m[1].index].values)[0]
        for i in range(4): v = m[q].values[:, o[i]]; s.append('<polyline fill="none" stroke="%s" stroke-width="1.5"%s points="%s"/>' % (color[i], ["", ' stroke-dasharray="7 4"', ' stroke-dasharray="2 3"', ' stroke-dasharray="9 3 2 3"'][n], " ".join(f"{X(a):.1f},{Y(b):.1f}" for a, b in zip(m[q].index, v / v.max()))))
x = 50
for text, style in [("Truth", 'stroke-width="7" stroke-opacity=".3"'), ("PARAFAC Studio", 'stroke-width="1.5"'), (tools["python"], 'stroke-width="1.5" stroke-dasharray="7 4"'), ("R, staRdom", 'stroke-width="1.5" stroke-dasharray="2 3"'), (tools["matlab"], 'stroke-width="1.5" stroke-dasharray="9 3 2 3"')]:
    s.append(f'<path d="M{x} 308h34" stroke="#333" {style}/><text x="{x + 41}" y="312" fill="#222">{text}</text>'); x += 62 + 7.2 * len(text)
open(f"{out}/figure.svg", "w", encoding="utf-8").write("\n".join(s + ["</svg>"]))
