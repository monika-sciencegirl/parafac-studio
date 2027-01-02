"""Fits the demo data with TensorLy, independently of PARAFAC Studio.

  python fit_python.py <demo folder> <output folder>

"app"  = the corrected EEMs that PARAFAC Studio exported: same data, other PARAFAC software.
"raw"  = the raw demo files, with every correction written again here in NumPy.
It also makes the true spectra and amounts again from the recipe of the demo data, and checks them against the raw files.
"""
import os
for v in ("OMP_NUM_THREADS", "OPENBLAS_NUM_THREADS", "MKL_NUM_THREADS"): os.environ[v] = "1"
import glob, sys, warnings
from concurrent.futures import ProcessPoolExecutor
import numpy as np, pandas as pd
from tensorly.cp_tensor import CPTensor, cp_to_tensor
from tensorly.decomposition import non_negative_parafac_hals

COMPONENTS, STARTS = range(2, 7), 6


# ---------------------------------------------------------------- the truth
class DotNetRandom:
    """The seeded random numbers of .NET (Knuth's subtractive generator)."""
    BIG = 2147483647
    def __init__(self, seed):
        s = [0] * 56; mj = 161803398 - seed; s[55] = mj; mk = 1
        for i in range(1, 55):
            ii = 21 * i % 55; s[ii] = mk; mk = mj - mk; mk += self.BIG if mk < 0 else 0; mj = s[ii]
        for _ in range(4):
            for i in range(1, 56): s[i] -= s[1 + (i + 30) % 55]; s[i] += self.BIG if s[i] < 0 else 0
        self.s, self.a, self.b = s, 0, 21
    def next(self):
        self.a = self.a % 55 + 1; self.b = self.b % 55 + 1
        v = self.s[self.a] - self.s[self.b]; v -= v == self.BIG; v += self.BIG if v < 0 else 0
        self.s[self.a] = v; return v / self.BIG

G = lambda x, m, s: np.exp(-0.5 * ((x - m) / s) ** 2)
def ex_true(x): return np.stack([G(x, 340, 32) + .7 * G(x, 245, 14), G(x, 260, 18) + .35 * G(x, 380, 34), G(x, 310, 22) + .5 * G(x, 240, 12), G(x, 276, 11) + .5 * G(x, 230, 9)], 1)
def em_true(m): return np.stack([G(m, 440, 38), G(m, 480, 46), G(m, 400, 28), G(m, 340, 20)], 1)

def truth(demo):
    ex, em, raman, rnd = 230 + 5. * np.arange(47), 280 + 4. * np.arange(85), (5200, 4700), DotNetRandom(7)
    def noise(): u = np.array([rnd.next() for _ in range(2 * 47 * 85)]); return (np.sqrt(-2 * np.log(1 - u[::2])) * np.cos(2 * np.pi * u[1::2])).reshape(85, 47)
    def water(day):
        x, m, r, s = ex[None], em[:, None], 1 / (1 / ex - .00034), raman[day] / 20.05
        return s * (350 / x) ** 4 * G(m, r, 8) + 40 * s * G(m, x, 5) + 6 * s * G(m, 2 * x, 6) + .15 * s * G(m, 2 * r, 9)
    noise(); noise(); amount, worst = np.zeros((32, 4)), 0
    for i in range(32):
        day = int(i >= 16); level = .4 + 1.2 * rnd.next()
        for f in range(4): amount[i, f] = level * (.15 + rnd.next()) * ((.5, 1.1)[day] if f == 3 else 1)
        A = lambda w: (.05 + .1 * level) * np.exp(-.016 * (w - 254))
        v = (em_true(em) * amount[i]) @ ex_true(ex).T * raman[day] * 10 ** (-(A(ex)[None] + A(em)[:, None]) / 2) + 1.15 * water(day)
        v += (4 + .01 * v) * noise(); file = pd.read_csv(f"{demo}/Samples/Day{day + 1}/S{i + 1:02}.csv", index_col=0).values
        worst = max(worst, np.max(np.abs(v - file) / np.maximum(1, np.abs(v))))
    assert worst < 1e-4, f"the amounts made here do not belong to these files ({worst})"
    print(f"Truth: all 32 raw files were made again from the true amounts (largest relative difference {worst:.1e})"); return amount


# ---------------------------------------------------------------- data
def from_app(demo):
    files = sorted(glob.glob(f"{glob.glob(demo + '/Results/*components')[-1]}/corrected_eems/S*.csv")); d = [pd.read_csv(f, index_col=0) for f in files]
    return np.stack([q.values for q in d]), d[0].index.values.astype(float), d[0].columns.values.astype(float)

def from_raw(demo):
    absorb = pd.read_csv(f"{demo}/Absorbance/absorbance_all.csv", index_col=0); absorb = absorb - absorb.loc[690:700].mean(); out = []
    for i in range(32):
        day, name = f"Day{1 + (i >= 16)}", f"S{i + 1:02}"
        q = pd.read_csv(f"{demo}/Samples/{day}/{name}.csv", index_col=0); em, ex = q.index.values.astype(float), q.columns.values.astype(float)
        v = q.values - pd.read_csv(f"{demo}/Blanks/{day}/milliQ.csv", index_col=0).values                                   # blank
        a = lambda w: np.interp(w, absorb.index, absorb[name]); v = v * 10 ** ((a(ex)[None] + a(em)[:, None]) / 2)             # inner filter
        r = pd.read_csv(f"{demo}/Raman/{day}/raman350.csv", index_col=0).iloc[:, 0].loc[371:428]; v = v / (np.trapezoid(r.values, r.index) - (r.iloc[0] + r.iloc[-1]) / 2 * 57)
        x, m = ex[None], em[:, None]; line = 1 / (1 / x - .00034)                                                              # scatter: cut out, never bridged
        v[(m < x + 15) | (abs(m - 2 * x) < 15) | (abs(m - line) < 12) | (abs(m - 2 * line) < 12)] = np.nan
        keep = (em >= 300) & (em <= 600); use = (ex >= 250) & (ex <= 450); out.append(np.maximum(v, 0)[keep][:, use])
    return np.stack(out), em[keep], ex[use]


# ---------------------------------------------------------------- PARAFAC
def fit(job):
    """TensorLy's non-negative HALS, from several random starts. Missing cells are filled with the model in each round, as in every EM-PARAFAC.
    All starts run to a loose limit, and the best two go on to the strict one. A line search (Bro 1998) makes it faster and cannot make the fit worse."""
    x, r, seed, starts = job; warnings.filterwarnings("ignore"); miss = np.isnan(x); rnd = np.random.default_rng(seed); seen = ~miss
    first = np.where(miss, np.nanmean(np.where(miss.all(0), 0, x), 0), x); x0 = np.where(miss, 0, x)
    def error(f): m = cp_to_tensor((None, f)); return np.sum(((x0 - m) * seen) ** 2), m
    def run(f, full, limit, rounds):
        old = np.inf
        for it in range(rounds):
            before = [q.copy() for q in f]; cp = non_negative_parafac_hals(full, r, n_iter_max=1, init=CPTensor((np.ones(r), f)), tol=0)
            f = [cp.factors[0] * cp.weights, *cp.factors[1:]]
            for q in (1, 2): n = np.linalg.norm(f[q], axis=0); n[n == 0] = 1; f[q] = f[q] / n; f[0] = f[0] * n
            sse, model = error(f)
            if it % 3 == 2:
                for step in (it + 2) ** .5, 2.:
                    g = [np.maximum(q + step * (q - o), 0) for q, o in zip(f, before)]; e, m = error(g)
                    if e < sse: f, sse, model = g, e, m; break
            full = np.where(miss, model, x)
            if it % 10 == 9:
                if old - sse <= limit * sse: break
                old = sse
        return sse, f, full
    done = sorted((run([rnd.random((n, r)) for n in x.shape], first, 1e-3, 300) for _ in range(starts)), key=lambda q: q[0])[:2]
    sse, (a, b, c), _ = min((run(f, full, 1e-6, 3000) for _, f, full in done), key=lambda q: q[0])      # 1e-6 over 10 rounds = 1e-7 each
    return sse, a, b, c

def core(x, a, b, c):
    """Core consistency (Bro & Kiers 2003). Missing cells are filled with the model."""
    r = a.shape[1]; full = np.where(np.isnan(x), np.einsum("ir,jr,kr->ijk", a, b, c), x)
    g = np.einsum("pi,qj,rk,ijk->pqr", *map(np.linalg.pinv, (a, b, c)), full, optimize=True); i = np.zeros((r,) * 3); i[(np.arange(r),) * 3] = 1
    return 100 * (1 - np.sum((g - i) ** 2) / r)

def tcc(x, y): return (x / np.linalg.norm(x, axis=0)).T @ (y / np.linalg.norm(y, axis=0))
def match(b, c, b0, c0):
    """Order of (b, c) that fits (b0, c0), and the similarity of each pair in emission and excitation."""
    from scipy.optimize import linear_sum_assignment
    e, x = tcc(b0, b), tcc(c0, c); _, o = linear_sum_assignment(-e * x); k = np.arange(len(o)); return o, e[k, o], x[k, o]


def main(demo, out):
    os.makedirs(out, exist_ok=True); amount = truth(demo); metrics, splits = [], []
    with ProcessPoolExecutor(8) as pool:
        for name, (x, em, ex) in {"app": from_app(demo), "raw": from_raw(demo)}.items():
            pd.DataFrame(amount * em_true(em).max(0) * ex_true(ex).max(0), [f"S{i + 1:02}" for i in range(32)]).to_csv(f"{out}/truth_fmax.csv")
            pd.DataFrame(em_true(em), em).to_csv(f"{out}/truth_em.csv"); pd.DataFrame(ex_true(ex), ex).to_csv(f"{out}/truth_ex.csv")
            norm = np.sqrt(np.nansum(x ** 2, (1, 2))); y = x / norm[:, None, None]; y[:, 2 * np.isfinite(y).sum(0) <= 32] = np.nan; seen = np.isfinite(y)
            jobs = [(y, r, 100 * r, STARTS) for r in COMPONENTS]
            quarter = [np.arange(q, 32, 4) for q in range(4)]; halves = [((0, 1), (2, 3)), ((0, 2), (1, 3)), ((0, 3), (1, 2))]
            parts = [(r, n, h) for r in COMPONENTS for n in range(3) for h in range(2)]
            jobs += [(y[np.sort(np.concatenate([quarter[q] for q in halves[n][h]]))], r, 7, 4) for r, n, h in parts]
            done = list(pool.map(fit, jobs)); best = {}
            for i, r in enumerate(COMPONENTS):
                sse, a, b, c = best[r] = done[i]
                res = (x - np.einsum("ir,jr,kr->ijk", a * norm[:, None], b, c))[seen]
                metrics.append((name, r, 100 * (1 - sse / np.nansum(y ** 2)), core(y, a, b, c), np.sqrt(np.mean(res ** 2)), np.mean(abs(res))))
            half = dict(zip(parts, done[len(COMPONENTS):]))
            for r in COMPONENTS:
                for n, test in enumerate(("AB vs CD", "AC vs BD", "AD vs BC")):
                    p, q = half[r, n, 0], half[r, n, 1]; _, e, k = match(p[2], p[3], q[2], q[3]); splits.append((name, r, test, k.min(), e.min(), min(k.min(), e.min()) >= .95))
            _, a, b, c = best[4]
            pd.DataFrame(b, em).to_csv(f"{out}/python_{name}_em.csv"); pd.DataFrame(c, ex).to_csv(f"{out}/python_{name}_ex.csv"); pd.DataFrame(a * norm[:, None] * b.max(0) * c.max(0)).to_csv(f"{out}/python_{name}_fmax.csv")
    pd.DataFrame(metrics, columns="data components explained core rmse mae".split()).to_csv(f"{out}/python_metrics.csv", index=False)
    pd.DataFrame(splits, columns="data components test min_ex min_em passed".split()).to_csv(f"{out}/python_splits.csv", index=False)
    print(pd.DataFrame(metrics, columns="data components explained core rmse mae".split()).to_string()); print(pd.DataFrame(splits).to_string())

if __name__ == "__main__": main(*sys.argv[1:3])
