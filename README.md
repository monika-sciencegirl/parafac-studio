<div align="center">

<img src="docs/images/logo.png" alt="PARAFAC Studio logo" width="140">

# PARAFAC Studio

**From raw fluorescence EEMs to a validated PARAFAC model and a full report, step by step.**

A free app for Windows and Mac, for researchers who work with excitation-emission matrices (EEMs).<br>
No programming, no MATLAB licence, no internet connection needed.

[![Release](https://img.shields.io/github/v/release/monika-sciencegirl/parafac-studio?label=release&color=1b64be)](https://github.com/monika-sciencegirl/parafac-studio/releases/latest)
![Platform](https://img.shields.io/badge/Windows-10%20%7C%2011-1b64be)
![Mac](https://img.shields.io/badge/macOS-15%20or%20newer-1b64be)
![.NET](https://img.shields.io/badge/.NET-10-6a4ce2)
[![Licence](https://img.shields.io/badge/licence-MIT-0a7d1c)](LICENSE)

### [⬇ Download for Windows (.exe)](https://github.com/monika-sciencegirl/parafac-studio/releases/latest/download/PARAFAC_Studio_Setup.exe) · [⬇ Download for Mac (.dmg)](https://github.com/monika-sciencegirl/parafac-studio/releases/latest/download/PARAFAC_Studio_Mac.dmg)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/components_dark.png">
  <img src="docs/images/components_light.png" alt="The Find components page, with fit, core consistency and split-half results for models with 2 to 6 components" width="860">
</picture>

</div>

## What it does

PARAFAC (parallel factor analysis) splits a set of fluorescence EEMs into a few independent signals. Each one is a **component** with an excitation spectrum, an emission spectrum, and an amount (Fmax) in every sample.

PARAFAC Studio does the whole analysis in one window. At each step it says what is fine, what needs attention, and what to do next.

```mermaid
flowchart LR
    A[1 Files] --> B[2 Check data] --> C[3 Correct] --> D[4 Find components] --> E[5 Validate] --> F[6 Report]
```

| Step | What happens |
|---|---|
| **1. Files** | Finds out which files are samples, blanks, absorbance or Raman scans. You can change every choice. |
| **2. Check data** | Looks for missing blanks, absorbance offsets, faulty wavelengths and other problems. |
| **3. Correct** | Applies the corrections and shows a picture of the sample after each one. |
| **4. Find components** | Fits models with different numbers of components, tests them and suggests one. |
| **5. Validate** | Checks how stable the model is, and which samples pull it or fit poorly. |
| **6. Report** | Writes the charts, tables, methods text and references. Saves them as a web page, PDF, Word and Excel. |

Or press **Run everything** and let the app do all six steps. Your raw files are never changed.

## Features

### Corrections
- Blank subtraction for EEMs and for UV-Vis absorbance, and absorbance baseline
- Inner filter correction and dilution factors
- Raman units (R.U.)
- 1st and 2nd order Rayleigh and Raman scatter: cut out, then interpolated or left empty
- The impossible region (excitation above emission) and values below zero
- A correction log that says how much of the data each step touched

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/stages_dark.png">
  <img src="docs/images/stages_light.png" alt="Six maps of one sample, from raw data to the fully corrected EEM" width="860">
</picture>

### Model and validation
- Non-negative PARAFAC with many random starts, using all processor cores
- Split-half validation (S4C6T3) and core consistency
- Split-half tests repeated with the samples divided in up to 50 other ways, so that a model that passed by luck is not suggested
- RMSE, mean error (MAE) and largest error of every model and every sample, and the RMSE of samples that were left out of the fit
- Leverage, residuals, bootstrap and spectral shape
- A test of whether the components depend on your correction choices
- Comparison with published models in the [OpenFluor](https://openfluor.org) text layout

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/validate_dark.png">
  <img src="docs/images/validate_light.png" alt="The Validate page, with test results and component spectra" width="860">
</picture>

### Optical indices

| From the EEM | From UV-Vis absorbance |
|---|---|
| Peaks B, T, N, A, M, C and their ratios | A254 and SUVA254 (needs DOC) |
| Fluorescence index (FI) | E2:E3 and E4:E6 |
| Biological index (BIX) and freshness (β:α) | Spectral slopes 275-295 and 350-400 nm |
| Humification index (HIX, two forms) | Slope ratio (SR) |
| Fluorescence regional integration (FRI) | |

A value that is too weak to trust is left empty or gets a remark.

### Figures and report
- 3D surfaces and other figures as PNG, TIFF, JPG or SVG, at the size and resolution you choose
- Empty axis boxes show in grey the value that the app uses
- Trends over time, group statistics, and correlations between components and indices
- A methods text with your real settings, references, and a checklist of what reviewers ask
- PDF and Word export with all charts and tables

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/3d_dark.png">
  <img src="docs/images/3d_light.png" alt="The 3D and figures page with a component drawn as a surface" width="860">
</picture>

### Easy to use
- Light and dark mode, with a switch on every page
- Searchable help for every step, setting and index (the **?** in the menu, or F1)
- A practice project with fully synthetic data, made by the app from mathematical formulas, with a known answer

## Install on Windows

1. Download [`PARAFAC_Studio_Setup.exe`](https://github.com/monika-sciencegirl/parafac-studio/releases/latest/download/PARAFAC_Studio_Setup.exe) (73 MB). All versions are on the [releases page](https://github.com/monika-sciencegirl/parafac-studio/releases).
2. Open it. If Windows shows a blue window, see [the Windows warning](#windows-protected-your-pc) below.
3. Follow the pages. You do not need administrator rights, .NET or any other program.
4. Start **PARAFAC Studio** from the Start menu.

You need 64-bit Windows 10 (version 1809 or newer) or Windows 11, and about 250 MB of free space. Saving as PDF uses Microsoft Edge or Chrome on your own computer.

### "Windows protected your PC"

When you open the Setup file, Microsoft Defender SmartScreen may show a blue window with this title. It appears because the file is new and has no digital signature yet, so Windows does not know the publisher.

1. Click **More info**.
2. Click **Run anyway**.

> [!IMPORTANT]
> Do this only if you downloaded the file from this GitHub page. To make sure that it is the original file, run this command in PowerShell in your download folder, and compare the result with the SHA-256 value in the [release notes](https://github.com/monika-sciencegirl/parafac-studio/releases/latest):
>
> ```powershell
> Get-FileHash .\PARAFAC_Studio_Setup.exe
> ```

## Install on a Mac

1. Download [`PARAFAC_Studio_Mac.dmg`](https://github.com/monika-sciencegirl/parafac-studio/releases/latest/download/PARAFAC_Studio_Mac.dmg) (35 MB) and open it.
2. Drag **PARAFAC Studio** to the **Applications** folder, and open it from there.

You need a Mac with Apple silicon (M1 or newer) and macOS 15 or newer. The app is signed and notarized by Apple.

## First analysis in five minutes

1. Press **Try demo data**. The app makes the data itself, in your Documents folder.
2. Press **Run everything**. The report opens when it is ready.
3. The app should suggest **4 components**, which is the number in the simulated data.

For your own data, press **Choose data folder** and pick the folder that holds your files, or drop it on the window. Then press **Run everything**.

The app works out the type of each file and shows it in the Files step, where you can change it. You do not need special folders, but names such as these help the app to recognise your files.

| Folder | Content | Needed? |
|---|---|---|
| `Samples` | One EEM grid per sample: emission in the first column, excitation in the first row | Yes. 20 or more is sensible, 8 is the lowest for split-half tests |
| `Blanks` | EEM of ultrapure water, measured on the same day | Strongly recommended |
| `Absorbance` | One file per sample, or one table with a column per sample | For the inner filter correction and the UV-Vis indices |
| `Raman` | Water emission scan at 350 nm excitation | Optional. Without it, the blank EEM is used |
| `Library` | Published models in OpenFluor layout | Optional |

File types: `csv`, `txt`, `dat`, `tsv` and `xlsx`.

## Terminal version

The same engine works from the command line, for example to run many projects. The installer can add the `parafac` command for you.

```powershell
parafac demo   "D:\Practice"             # make a practice project
parafac scan   "D:\MyData"               # show what each file was recognised as
parafac run    "D:\MyData" --range 2-7   # run everything and write the report
parafac selftest                         # check that the program works here
```

## Build from source

For the Windows app, you need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The code uses no outside packages.

```powershell
git clone https://github.com/monika-sciencegirl/parafac-studio.git
cd parafac-studio
dotnet run --project src/ParafacStudio.App             # start the app
dotnet run --project src/ParafacStudio.Cli -- selftest # run the tests
```

For the Mac app, see [`mac/README.md`](mac/README.md).

To build, test and install in one go, run `.\setup.ps1`. Add `-MakeInstaller` to make the Setup file too.

| Folder | Content |
|---|---|
| `src/ParafacStudio.Core` | Reading files, corrections, PARAFAC, validation, indices, charts and reports |
| `src/ParafacStudio.App` | The Windows app |
| `mac`, `src/ParafacStudio.Bridge` | The Mac app, and the program that connects it to the calculations |
| `src/ParafacStudio.Cli` | The `parafac` command and the self-test |
| `validation` | Comparison with Python, R and MATLAB: report, scripts and results |
| `assets` | Logo and installer pictures |

## How it is tested

`parafac selftest` runs the whole chain on simulated data with a known answer. It checks, among other things, that the 4 true components are found, that their spectra match the truth (similarity 0.9996), and that their amounts are recovered in Raman units (mean error 1.2 %).

### Comparison with Python, R and MATLAB

The same test data were also analysed with TensorLy (Python), multiway and staRdom (R) and drEEM (MATLAB). All of them find the same 4 components:

| 4 components | PARAFAC Studio | Python, TensorLy | R, staRdom | MATLAB, drEEM |
|---|---|---|---|---|
| Explained variation | 99.98 % | 99.98 % | 99.98 % | 99.98 % |
| Core consistency | 100 % | 100 % | 100 % | 100 % |
| Split-half tests passed | 3 of 3 | 3 of 3 | 3 of 3 | 3 of 3 |
| Mean error of the amounts | 1.25 % | 1.42 % | 1.44 % | 1.17 % |

The programs differ mainly in one place: the excitation spectrum of component 4 where the removed scatter hides its signal. The [full report](validation/README.md) has the method, all results, the limits and the scripts to repeat it.

Every real data set is different. Look at the warnings and the validation page before you publish.

## Scientific basis

The methods follow the published literature. The main sources are:

- **PARAFAC:** Bro (1997); Stedmon & Bro (2008); Murphy et al. (2013)
- **Core consistency:** Bro & Kiers (2003)
- **Inner filter and Raman units:** Kothawala et al. (2013); Lawaetz & Stedmon (2009)
- **Indices:** McKnight et al. (2001); Cory & McKnight (2005); Huguet et al. (2009); Ohno (2002); Zsolnay et al. (1999); Helms et al. (2008); Weishaar et al. (2003)
- **Peaks and regions:** Coble (1996, 2007); Chen et al. (2003)
- **OpenFluor:** Murphy et al. (2014)

Every report contains the full reference list.

## Privacy

The app works on your own computer and does not send your data anywhere.

## Citation

If PARAFAC Studio helps your research, please give credit to the developers and cite it with its version number:

> Monika & Raoniar, R. (2026). *PARAFAC Studio* (version 1.4.0) [Computer software]. https://github.com/monika-sciencegirl/parafac-studio

## Developers

**Dr. Monika** · [drmonikamahajan.com](https://www.drmonikamahajan.com)<br>
**Dr. Rahul Raoniar** · [rahulraoniar.com](https://www.rahulraoniar.com)

Found a problem or have an idea? [Open an issue](https://github.com/monika-sciencegirl/parafac-studio/issues). Please do not attach unpublished data.

## Licence and credit

PARAFAC Studio is released under the [MIT License](LICENSE).

- **Free for everyone.** You may use, copy, change and share it, for research, teaching and commercial work.
- **Give credit to the developers.** Every copy, and every program built on this code, must keep the copyright notice with the names of **Dr. Monika** and **Dr. Rahul Raoniar**. If you use the app for a publication, please cite it as shown under [Citation](#citation).
- **No warranty.** Check your results before you publish them.

Copyright © 2026 Dr. Monika and Dr. Rahul Raoniar. See also the [terms](TERMS.txt).
