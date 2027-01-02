# Comparison with Python, R and MATLAB

Does PARAFAC Studio give the same answer as the software that researchers already use? This page compares it with three independent programs on test data whose true answer is known. All scripts are in this folder, so that anyone can repeat the comparison.

| Program | Version | PARAFAC by | Author of the method or package |
|---|---|---|---|
| PARAFAC Studio | 1.4.0 (build 3) | own code in C# | Dr. Monika and Dr. Rahul Raoniar |
| Python 3.13.9 | TensorLy 0.10.0 | `non_negative_parafac_hals` | Kossaifi et al. (2019) |
| R 4.6.0 | multiway 1.0.7 and staRdom 1.1.32 | `parafac`, `eem_parafac` | Helwig; Pucher et al. (2019) |
| MATLAB R2026b | drEEM 2.26.9 | `fitparafac` (engine parafac3w) | Murphy et al. (2013); Wünsch |

## Summary

**All four programs find the same four components, and they match the true answer.**

| | PARAFAC Studio | Python, TensorLy | R, staRdom | MATLAB, drEEM |
|---|---|---|---|---|
| Explained variation | 99.98 % | 99.98 % | 99.98 % | 99.98 % |
| Core consistency | 100 % | 100 % | 100 % | 100 % |
| Split-half tests passed | 3 of 3 | 3 of 3 | 3 of 3 | 3 of 3 |
| Peak positions equal to the truth | 4 of 4 | 4 of 4 | 4 of 4 | 4 of 4 |
| Mean error of the amounts | 1.25 % | 1.42 % | 1.44 % | 1.17 % |

*Models with 4 components. Python, R and MATLAB started from the raw files and made their own corrections.*

- **Same data, other software:** Fmax differs by 0.4 to 0.5 % on average from PARAFAC Studio, and the emission spectra are equal (similarity 0.9999 or more).
- **Number of components:** 4 is the largest number that passes all three split-half tests, in every program.
- **One main difference:** the excitation spectrum of component 4 above about 370 nm, where the removed scatter hides its signal. There the programs disagree, and the similarity of drEEM to the truth falls to 0.89. See [What the differences mean](#what-the-differences-mean).

![Excitation and emission spectra of the four components. The results of all four programs follow the truth, except for component 4 above about 350 nm excitation.](figure.svg)

*The spectra of the four components, each scaled to a maximum of 1. Wide pale lines: the truth. Thin lines: PARAFAC Studio, and the other programs from the raw files.*

## The test data

The data are the demo data of the app (**Try demo data**, or `parafac demo <folder>`). They are simulated, so the true answer is known:

- 32 samples on 2 days, excitation 230-460 nm in steps of 5 nm, emission 280-616 nm in steps of 4 nm
- 4 components. Each spectrum is a sum of Gaussian curves:

| Component | Excitation: centre, width (relative height) | Emission: centre, width |
|---|---|---|
| 1 | 340, 32 nm (1) and 245, 14 nm (0.7) | 440, 38 nm |
| 2 | 260, 18 nm (1) and 380, 34 nm (0.35) | 480, 46 nm |
| 3 | 310, 22 nm (1) and 240, 12 nm (0.5) | 400, 28 nm |
| 4 | 276, 11 nm (1) and 230, 9 nm (0.5) | 340, 20 nm |

- random amounts for each sample, in Raman units
- the disturbances of a real measurement: inner filter effect, 1st- and 2nd-order Rayleigh and Raman scatter (15 % stronger in samples than in the blank), a lamp that is 10 % weaker on day 2, and random noise (4 counts + 1 % of the signal)

The recipe is in [`DemoData.cs`](../src/ParafacStudio.Core/DemoData.cs). The Python script makes the true amounts again from this recipe and checks them: all 32 raw files are reproduced, with a largest relative difference of 5 × 10⁻⁶. So the truth used here does not come from the results of the app.

## Method

**Test 1, the same corrected data.** The corrected EEMs that PARAFAC Studio exports (`corrected_eems`) were fitted with the other programs. This tests only the PARAFAC calculation.

**Test 2, from the raw files.** Each program also made the corrections itself: absorbance baseline (690-700 nm), blank subtraction, inner filter correction (absorbance method), Raman normalisation (ex 350, em 371-428 nm) and removal of scatter. This tests the whole chain. staRdom and drEEM used their own functions, and the Python version was written in NumPy. Two differences are on purpose:

- The other programs leave all scatter bands empty. PARAFAC Studio bridges three of the four (1st-order Raman, 2nd-order Rayleigh and Raman), which is its standard setting.
- drEEM takes the Raman area from the water EEM (one point every 4 nm), and the others from the separate Raman scan (every 1 nm).

Settings that were the same everywhere:

| Setting | Value |
|---|---|
| Range | Excitation 250-450 nm, emission 300-600 nm |
| Scatter removed | Rayleigh ± 15 nm, Raman ± 12 nm, and emission below excitation |
| Constraint | Non-negative in all three modes |
| Scaling | Each sample to unit norm during the fit, reversed for Fmax |
| Components | 2 to 6, with 6 random starts each |
| Split-half | S4C6T3: samples 1, 5, 9 ... = A, 2, 6, 10 ... = B, and so on; AB vs CD, AC vs BD, AD vs BC; 4 random starts (staRdom: 6) |

Limits for convergence: PARAFAC Studio 10⁻⁷ (relative change of the error), Python the same, R and MATLAB 10⁻⁸ (the recommended values of staRdom and drEEM).

**What was compared**

- *Similarity of spectra:* Tucker's congruence coefficient. 1 means the same shape, and 0.95 is the usual limit for "equal" (Lorenzo-Seva & ten Berge 2006). The tables show the lowest value of the four components.
- *Fmax:* mean absolute difference in percent over all samples and components, and the lowest correlation of the four components.
- *Explained variation, core consistency, RMSE and MAE* of the same model in each program. RMSE and MAE are in Raman units (R.U.).

## Results

### Test 1: the same corrected data, other PARAFAC software

| 4 components | Explained | Core consistency | RMSE (R.U.) | MAE (R.U.) | Split-half passed |
|---|---|---|---|---|---|
| PARAFAC Studio | 99.9794 % | 99.99 % | 0.005724 | 0.003570 | 3 of 3 |
| Python, TensorLy | 99.9795 % | 100.00 % | 0.005704 | 0.003557 | 3 of 3 |
| R, multiway | 99.9795 % | 99.99 % | 0.005705 | 0.003557 | 3 of 3 |
| MATLAB, drEEM | 99.9790 % | 100.00 % | 0.005771 | 0.003627 | 3 of 3 |

| Compared with PARAFAC Studio | Excitation spectra | Emission spectra | Fmax, mean difference | Fmax, correlation |
|---|---|---|---|---|
| Python, TensorLy | 0.99152 | 0.99999 | 0.51 % | 0.999984 |
| R, multiway | 0.99678 | 0.99999 | 0.39 % | 0.999992 |
| MATLAB, drEEM | 0.90437 | 0.99998 | 0.54 % | 0.999975 |

### Test 2: from the raw files, with the corrections of the other software

| 4 components | Explained | Core consistency | RMSE (R.U.) | Split-half passed |
|---|---|---|---|---|
| Python, TensorLy | 99.9842 % | 100.00 % | 0.005199 | 3 of 3 |
| R, staRdom | 99.9842 % | 100.00 % | 0.005193 | 3 of 3 |
| MATLAB, drEEM | 99.9839 % | 100.00 % | 0.005250 | 3 of 3 |

| Compared with PARAFAC Studio | Excitation spectra | Emission spectra | Fmax, mean difference | Fmax, correlation |
|---|---|---|---|---|
| Python, TensorLy | 0.99701 | 0.99980 | 0.77 % | 0.999984 |
| R, staRdom | 0.99506 | 0.99979 | 0.66 % | 0.999984 |
| MATLAB, drEEM | 0.89600 | 0.99980 | 0.77 % | 0.999978 |

### Against the true answer

PARAFAC Studio, and the other programs from the raw files (test 2). "Visible part" is explained [below](#what-the-differences-mean).

| Compared with the truth | Excitation spectra | Excitation, visible part | Emission spectra | Amounts, mean error | Amounts, correlation |
|---|---|---|---|---|---|
| PARAFAC Studio | 0.99965 | 0.99990 | 0.99963 | 1.25 % | 0.999979 |
| Python, TensorLy | 0.99588 | 0.99991 | 0.99995 | 1.42 % | 0.999994 |
| R, staRdom | 0.99398 | 0.99963 | 0.99997 | 1.44 % | 0.999993 |
| MATLAB, drEEM | 0.88962 | 0.99518 | 0.99995 | 1.17 % | 0.999994 |

| Peak, excitation / emission (nm) | 1 | 2 | 3 | 4 |
|---|---|---|---|---|
| Truth | 340 / 440 | 260 / 480 | 310 / 400 | 275 / 340 |
| PARAFAC Studio | 340 / 440 | 260 / 480 | 310 / 400 | 275 / 340 |
| Python, TensorLy | 340 / 440 | 260 / 480 | 310 / 400 | 275 / 340 |
| R, staRdom | 340 / 440 | 260 / 480 | 310 / 400 | 275 / 340 |
| MATLAB, drEEM | 340 / 440 | 260 / 480 | 310 / 400 | 275 / 340 |

### How many components?

Test 1, all models. "Core" is the core consistency.

| Components | PARAFAC Studio | Python, TensorLy | R, multiway | MATLAB, drEEM |
|---|---|---|---|---|
| 2 | 94.792 %, core 99.92 %, split-half 3 of 3 | 94.792 %, core 99.92 %, split-half 3 of 3 | 94.792 %, core 99.93 %, split-half 3 of 3 | 94.786 %, core 99.92 %, split-half 3 of 3 |
| 3 | 97.828 %, core 95.25 %, split-half 1 of 3 | 97.828 %, core 95.91 %, split-half 0 of 3 | 97.828 %, core 87.61 %, split-half 0 of 3 | 97.822 %, core 94.64 %, split-half 1 of 3 |
| 4 | 99.979 %, core 99.99 %, split-half 3 of 3 | 99.979 %, core 100.00 %, split-half 3 of 3 | 99.979 %, core 99.99 %, split-half 3 of 3 | 99.979 %, core 100.00 %, split-half 3 of 3 |
| 5 | 99.980 %, core below 0, split-half 1 of 3 | 99.981 %, core below 0, split-half 0 of 3 | 99.980 %, core below 0, split-half 0 of 3 | 99.981 %, core 94.58 %, split-half 0 of 3 |
| 6 | 99.980 %, core below 0, split-half 1 of 3 | 99.982 %, core below 0, split-half 0 of 3 | 99.981 %, core below 0, split-half 0 of 3 | 99.981 %, core below 0, split-half 0 of 3 |

## What the differences mean

**Excitation of component 4 above about 370 nm.** This component emits near 340 nm. At excitation above about 370 nm, less than 10 % of its highest emission lies outside the removed scatter and the region of emission below excitation, so the data hardly say anything about this part of the spectrum. The true value there is practically 0. The fits without any other rule leave small values that depend on noise: up to 0.14 of the maximum in Python, 0.10 in R and 0.27 in drEEM. In drEEM, component 3 shows a smaller effect of the same kind above about 425 nm. PARAFAC Studio adds a very weak pull towards zero (a ridge of 0.1 %, named in its methods text), and stays at 0.03 or below. This is why its excitation spectra are closest to the truth in this data set. In the column "visible part", only wavelengths are compared where at least 10 % of the highest emission of the component can be seen. There, every program reaches 0.995 or more. **Spectra should not be interpreted where scatter removal hides the component, in any program.**

**Core consistency with 5 components.** It is below 0 in PARAFAC Studio, Python and R, but 95 % in drEEM (77 % from the raw files). The explained variation is almost the same as with 4 components, so the fifth component describes only noise, and its shape depends on the random start and on when a program stops. drEEM also rejects this model, because it passes none of the three split-half tests (two of three from the raw files). Core consistency alone is therefore not enough to choose the number of components.

**Three components.** No program passes more than one of the three split-half tests. The one that sometimes passes is AC vs BD: in PARAFAC Studio and drEEM, and in Python only from the raw files.

**Six components.** In some halves no start of drEEM converged within 5000 rounds. These tests count as not passed.

**Amounts.** All programs are 1.2 to 1.4 % away from the truth on average. The error is similar everywhere, also where the corrections were written separately, so it comes mostly from the noise and the corrections and not from the PARAFAC calculation.

**Explained variation in test 2** is slightly higher than in test 1 (99.984 % and 99.979 %), because the other programs leave scatter bands empty, and PARAFAC Studio bridges three of them. Bridged cells are estimates and fit a little less well.

**Two notes for users of the R packages.** In staRdom 1.1.32 the columns `tcc_ex` and `tcc_em` of `splithalf_tcc()` are the other way round, so `fit_r.R` calculates these values from the spectra. And multiway 1.0.7 needed more than ten times as many rounds when the values of the data were very small. Scaling them to about 1, as staRdom does, solves this.

## Limits of this comparison

- The data are simulated. They follow the PARAFAC model exactly, apart from noise and scatter. Real samples can contain more fluorophores, interactions, and faults of the instrument, so agreement here does not prove that a model of real data is right.
- It is one data set with four clearly different components. Weak or very similar components are harder for every program.
- The comparison covers the corrections, the PARAFAC fit, core consistency and split-half validation. Optical indices, leverage and bootstrap were not compared.
- The comparison was made by the developers of PARAFAC Studio. Everything needed to check it is in this folder.

## Repeat it

You need PARAFAC Studio with the `parafac` command, and Python, R and MATLAB or only the one that interests you. `compare.py` needs the results of all three. Run these commands in the folder `validation`:

```powershell
parafac demo demo                         # make the test data
parafac run demo                          # analyse them with PARAFAC Studio

pip install tensorly numpy pandas scipy
python fit_python.py demo out

Rscript -e "install.packages(c('multiway', 'staRdom'))"
Rscript fit_r.R demo out app
Rscript fit_r.R demo out raw

matlab -batch "fit_matlab('demo', 'out')"     # needs the drEEM toolbox

python compare.py demo out                # writes out/results.md and out/figure.svg
```

It takes a few minutes for each program. Random starts differ between computers, so the last digits can differ too.

| File | Content |
|---|---|
| [`fit_python.py`](fit_python.py) | The true answer, the corrections in NumPy, and the fits with TensorLy |
| [`fit_r.R`](fit_r.R) | The fits with multiway, and the whole chain with staRdom |
| [`fit_matlab.m`](fit_matlab.m) | The fits and the whole chain with drEEM |
| [`compare.py`](compare.py) | Makes the tables and the figure |
| [`results`](results) | Spectra, Fmax, metrics and split-half results of every program, and the truth, as CSV |

## References

- Bro R., Kiers H.A.L. (2003). A new efficient method for determining the number of components in PARAFAC models. *Journal of Chemometrics* 17, 274-286.
- Kossaifi J., Panagakis Y., Anandkumar A., Pantic M. (2019). TensorLy: Tensor learning in Python. *Journal of Machine Learning Research* 20(26), 1-6.
- Lorenzo-Seva U., ten Berge J.M.F. (2006). Tucker's congruence coefficient as a meaningful index of factor similarity. *Methodology* 2, 57-64.
- Murphy K.R., Stedmon C.A., Graeber D., Bro R. (2013). Fluorescence spectroscopy and multi-way techniques. PARAFAC. *Analytical Methods* 5, 6557-6566.
- Pucher M., Wünsch U., Weigelhofer G., Murphy K., Hein T., Graeber D. (2019). staRdom: versatile software for analyzing spectroscopic data of dissolved organic matter in R. *Water* 11, 2366.
- Helwig N.E. multiway: Component models for multi-way data. R package, [CRAN](https://cran.r-project.org/package=multiway).
