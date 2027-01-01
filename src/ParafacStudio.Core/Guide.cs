namespace ParafacStudio.Core;

/// <summary>One chapter of the help. Lines: "## " heading, "- " point, "1. " step, "{settings:A,B}" explains settings, "{indices}" lists the indices.</summary>
public sealed record HelpTopic(string Key, string Title, string Text);
/// <summary>Kind: # heading, - point, 1 step, blank = plain text. Head is the heading above the line.</summary>
public sealed record HelpLine(char Kind, string Label, string Text, string Head);
public sealed record SettingHelp(string Label, string Tip);

/// <summary>The built-in help. Labels and explanations of the settings stand here only once, and are used by the pages, the mouse tips and the guide.</summary>
public static class Guide
{
    public static readonly Dictionary<string, SettingHelp> Settings = new()
    {
        ["Study"] = new("Type of study", "Qualitative: only peak shapes and positions matter. Quantitative: amounts are compared, so dilution factors matter. Quenching: a metal or other quencher was added, so every titration step needs its dilution factor. This choice changes the advice, not the calculation."),
        ["AbsBaseline"] = new("Subtract absorbance baseline", "Subtracts the mean absorbance of a long-wavelength window, where dissolved matter hardly absorbs. This removes a constant offset from particles, bubbles or the cell."),
        ["AbsBaseFrom"] = new("Baseline window from (nm)", "Start of that window. 690 nm is usual when the scan ends at 700 nm."),
        ["AbsBaseTo"] = new("Baseline window to (nm)", "End of that window. The scan must reach this far."),
        ["PathLengthCm"] = new("Absorbance cell (cm)", "Path length of the absorbance cell. A standard quartz cell is 1 cm. Used for the inner filter correction, A254 and the absorption coefficients."),
        ["SubtractBlank"] = new("Subtract blank", "Subtracts the ultrapure-water EEM of the same day. This removes most of the Raman scatter and the background of the cell and the instrument."),
        ["BlankFirst"] = new("Blank first, then inner filter", "On: the blank is subtracted before every other correction. Off: the inner filter correction comes first, as in some published protocols. The difference is small for dilute samples."),
        ["InnerFilter"] = new("Inner filter correction", "Corrects the light that the sample itself absorbs, with F x 10^((Aex + Aem) / 2). Needs absorbance for every sample."),
        ["RamanNormalise"] = new("Raman units", "Divides every EEM by the area of the water Raman peak. The result (R.U.) can be compared between days, instruments and papers."),
        ["RamanEx"] = new("Raman peak: excitation (nm)", "Excitation of the water Raman peak. 350 nm is the standard."),
        ["RamanFrom"] = new("Raman peak: from (nm)", "Start of the integration. 371 nm is the standard."),
        ["RamanTo"] = new("Raman peak: to (nm)", "End of the integration. 428 nm is the standard."),
        ["RemoveScatter"] = new("Remove scatter", "Main switch for the four scatter bands. Leave it on. Scatter does not follow the PARAFAC model and creates false components."),
        ["Rayleigh1"] = new("1st Rayleigh half-width (nm)", "Emission = excitation. 15 cuts 15 nm on each side of the line. 10 to 15 nm is usual."),
        ["Rayleigh1Fix"] = new("1st Rayleigh: what to do", "There is no fluorescence on the lower side of this band, so it can only be bridged when the impossible region is set to zero. Otherwise it stays empty, which PARAFAC handles well."),
        ["Raman1"] = new("1st Raman half-width (nm)", "The water Raman line lies 3400 per cm below the excitation energy, for example at 397 nm for 350 nm excitation. 10 to 15 nm is usual."),
        ["Raman1Fix"] = new("1st Raman: what to do", "Cut and interpolate bridges the band from both sides with a smooth curve that cannot overshoot."),
        ["Rayleigh2"] = new("2nd Rayleigh half-width (nm)", "Emission = 2 x excitation. 10 to 15 nm is usual. Widen it if a ridge is still visible."),
        ["Rayleigh2Fix"] = new("2nd Rayleigh: what to do", "Cut and interpolate bridges the band from both sides."),
        ["Raman2"] = new("2nd Raman half-width (nm)", "Twice the wavelength of the Raman line. It is weak and often lies outside the measured range."),
        ["Raman2Fix"] = new("2nd Raman: what to do", "Cut and interpolate bridges the band from both sides."),
        ["Impossible"] = new("Region Ex > Em", "Emission cannot have a shorter wavelength than excitation. Missing leaves these cells out of the fit. Zero sets them to 0, which some protocols do, and lets the 1st Rayleigh band be bridged down to 0."),
        ["Negatives"] = new("Values below zero", "Negative values appear when the blank is subtracted from a weak signal. Zero is the default. Missing (NaN) removes them, but then only the upper half of the noise is left and weak samples come out too high. In a test with simulated noisy data, weak amounts were 23 % too high with Missing, 6 % with Zero and 2 % with Keep."),
        ["ExMin"] = new("Excitation from (nm)", "Lowest excitation used in the model. Below 240 to 250 nm the lamp is weak and noise is high."),
        ["ExMax"] = new("Excitation to (nm)", "Highest excitation used in the model."),
        ["EmMin"] = new("Emission from (nm)", "Lowest emission used in the model."),
        ["EmMax"] = new("Emission to (nm)", "Highest emission used in the model."),
        ["EmStep"] = new("Emission step (nm, 0 = as measured)", "A step such as 5 nm makes the model faster and less noisy. 0 keeps every measured point. In a new project the app sets 5 nm by itself when the points are less than 0.75 nm apart."),
        ["EmAverage"] = new("Average all points in each step", "On: every measured point counts. Off: only single points are read."),
        ["NormaliseSamples"] = new("Unit norm while fitting", "Gives weak and strong samples the same weight during the fit. It is undone before results are reported. Useful when concentrations differ a lot. Switch it off when weak samples are mostly noise."),
        ["IndexWindow"] = new("Index window (+/- nm)", "Fluorescence indices are read from the mean of all points within this distance. That lowers noise."),
        ["MinSlopeR2"] = new("Lowest R2 of a slope (0-1)", "The slope ratio is only given when both straight-line fits reach this value."),
        ["MinComponents"] = new("Components from", "Lowest number of components to try."),
        ["MaxComponents"] = new("Components to (up to 8)", "Highest number to try. Go one or two above the number you expect, so that you can see where the model breaks down."),
        ["Starts"] = new("Random starts", "PARAFAC can stop in a local optimum. Each start begins somewhere else, and the best fit is kept. Use 20 or more for a paper."),
        ["MaxIterations"] = new("Maximum iterations", "Raise it when the app says that a fit had not settled."),
        ["Tolerance"] = new("Convergence limit", "The fit stops when the relative improvement is smaller than this."),
        ["StabilityRuns"] = new("Bootstrap runs (0 = off)", "Refits the model with resampled samples. Use 0, or 5 and more. The spread shows how firm each spectrum is."),
        ["Sensitivity"] = new("Test other correction choices", "Refits the chosen model with wider bands, other treatment of negative values and so on. It shows whether a component depends on how you corrected the data."),
        ["RequireCore"] = new("Core consistency must pass", "On: only models that reach the lowest core consistency can be suggested."),
        ["MinCoreConsistency"] = new("Lowest core consistency (%)", "Near 100: ideal PARAFAC structure. Near 0 or below: usually too many components. Valid models of natural organic matter can also be low."),
        ["MinSplitsPassed"] = new("Split-half tests to pass (of 3)", "How many of the three comparisons must agree. 3 of 3 is the strictest."),
        ["MatchThreshold"] = new("Split-half similarity (0-1)", "Tucker congruence that counts as the same spectrum. 0.95 is the usual limit. It is also used for the comparison with published models."),
        ["SplitBy"] = new("How samples are divided", "Random: by chance. Alternating: in the order of the list. WholeGroups: samples of one group stay together. That is the strictest, because the component must then appear in different groups."),
        ["SplitStarts"] = new("Random starts per half", "More starts make the split-half test more reliable, and slower."),
        ["SplitSeed"] = new("Split number (other = new split)", "Another number divides the samples in another way. A good model passes with several numbers."),
        ["SplitRepeats"] = new("Extra splits to try (0 = off)", "Repeats the split-half tests with the samples divided in other ways. A number of components is suggested only when it passes in at least 80 % of them. With fewer than 10, an unstable model can still pass by luck."),
        ["MinGain"] = new("Lowest gain per component (%)", "How much of the remaining variation an extra component must remove. Lower it to look for minor components."),
        ["MaxTwinSimilarity"] = new("Twin components from (0-1)", "Two components more alike than this count as twins. That means one component too many."),
    };

    /// <summary>Plain words for the choices in the lists.</summary>
    public static string Word(object choice) => choice switch
    {
        BandFix.Interpolate => "Cut and interpolate", BandFix.Missing => "Cut, leave empty (NaN)", BandFix.Keep => "Keep",
        ImpossibleFix.Missing => "Leave empty (NaN)", ImpossibleFix.Zero => "Set to zero", ImpossibleFix.Keep => "Keep",
        NegativeFix.Zero => "Set to zero", NegativeFix.Missing => "Leave empty (NaN)", NegativeFix.Keep => "Keep",
        SplitMode.WholeGroups => "Whole groups", _ => choice.ToString()!
    };

    public static readonly HelpTopic[] Topics =
    [
        new("start", "Start here: the whole way in ten minutes", """
            PARAFAC (parallel factor analysis) splits a set of fluorescence EEMs into a few independent signals. Each signal is one component with an excitation spectrum, an emission spectrum, and an amount (Fmax) in every sample.
            ## Practise first
            1. Press Project on the left, then Try demo data. The app makes simulated data with 4 known components, in the folder PARAFAC Studio in your Documents.
            2. Press Run everything. This takes less than a minute on most computers.
            3. The report opens in your browser. The app should suggest 4 components.
            4. Click through the steps on the left and compare them with this guide.
            ## Your own data
            1. Press Choose data folder on the Project page, and pick the folder that holds your files. At the start you can also drop the folder on the window. The app finds the files, also in sub-folders.
            2. No files there yet? Choose an empty folder, and press Add files or paste your files into it in File Explorer. To go on with earlier work, click it under Recent projects.
            3. Files: check that every file has the right type.
            4. Check data: read the findings, and look at a few raw maps.
            5. Correct: choose the corrections, press Apply corrections, and look at the picture of every correction.
            6. Find components: press Fit and test all. Compare the numbers of components.
            7. Validate: press Validate. Read every amber line.
            8. Report: press Write report. You get the report, tables, charts and a methods text.
            Run everything does all steps in one go. Your raw files are never changed.
            ## The window
            - Left: the steps. The mark in front shows the state. Green tick: fine. Amber !: it works, but read the advice. Red cross: solve this first. Grey circle: not run yet.
            - Bottom: what the app is doing. Stop ends a long calculation.
            - Help (the ? icon in the menu): opens this guide. Type a word in the search box to find it in every chapter.
            - Help for this step, or the F1 key: opens the guide at the right chapter.
            - Rest the mouse on a setting to read what it does.
            """),

        new("prepare", "Before you start: which files do I need?", """
            - Sample EEMs (required). One grid per sample: emission in the first column, excitation in the first row. 20 samples or more is a sensible minimum. 8 is the lowest number for split-half validation.
            - Blank EEM (strongly recommended). Ultrapure water, measured on the same day with the same settings.
            - Absorbance (needed for the inner filter correction and for A254, E2:E3, E4:E6 and the slope ratio). One file per sample, or one table with a column per sample. Scan 200 to 700 nm if you can.
            - Absorbance blank (optional). A column or file with the word blank in its name. You do not need it if the spectrophotometer was zeroed with the blank.
            - Raman (optional). Water emission scan at 350 nm excitation. Without it, the 350 nm line of the blank EEM is used.
            - Library (optional). Published models in OpenFluor text layout.
            File types: csv, txt, dat, tsv and xlsx. An Excel file may have several sheets.
            ## File names
            - Use one short code per sample in all its files, for example S01.csv and S01_abs.csv.
            - Put the word blank or milliQ in the names of blanks.
            - Several days: make one sub-folder per day, with the same names in Samples, Blanks and Raman. Each sample is then paired with the blank and Raman scan of its own day.
            - Time series: end the name with the time, for example ABC_30MIN, ABC_24H or S1_2d. The app then draws Fmax against time.
            ## Instrument exports with one folder per sample
            Folders that hold a file such as Analyst 1.CSV next to Sample Table.csv and Result Table.csv are read as they are. The folder name becomes the sample name, and the part before the last _ becomes the group.
            A code in square brackets in an absorbance header, such as 5 min [ABC_5M], is paired with the sample ABC_5MIN. Exact copies of a sample are unticked, so that nothing counts twice.
            ## In the laboratory
            - Filter the samples (0.45 um or finer). Particles scatter light in both measurements.
            - Keep the absorbance below about 0.3 per cm at 254 nm if you can, or dilute.
            - Use the same instrument method for all samples, and measure replicates.
            - Check that the instrument exports spectrally corrected data. The app cannot do that correction.
            """),

        new("files", "Step 1: Files", """
            Here you tell the app what each file is.
            1. Files that you paste into the folder appear when you come back to this page. If not, press Scan project folder. You can also drop files or folders on the window, or use the Add buttons.
            2. Look at the Type column. The app looks at the numbers first: a full grid is an EEM, two columns are a spectrum. Then it looks at the names. A blank looks just like a sample, so its name or folder must say that it is a blank.
            3. Look at every row with Low certainty, and correct the type if needed. Your choice is kept when you scan again.
            4. Untick a file in the Use column to leave it out.
            5. Fill in the other columns if you need them.
            6. Press Apply and check data.
            ## The columns
            - Day / batch: pairs a sample with the blank and Raman scan that have the same word here.
            - Group: a site, a treatment or a season. Used for colours, statistics and the split by whole groups.
            - Dilution: final volume / volume of sample. 1 mL made up to 10 mL gives 10. Undiluted is 1.
            - DOC (mg/L): dissolved organic carbon of the undiluted sample. Only needed for SUVA254. 0 means not measured.
            ## Dilution in detail
            - Measure absorbance on the same diluted solution as the fluorescence, or the inner filter correction is wrong.
            - Qualitative study: the factor can stay at 1, but then do not compare Fmax between samples.
            - Quenching with a metal: use (start volume + added metal solution) / start volume, multiplied by any earlier dilution. Example: 0.03 mL added to 3 mL gives 1.01. Without it, dilution looks like quenching, and the binding constant comes out too high.
            ## Settings on this page
            {settings:Study}
            """),

        new("check", "Step 2: Check data", """
            The app reads all files, pairs each sample with its absorbance, and looks for common problems.
            1. Read the findings from the top. The most serious ones come first.
            2. Choose a sample below the findings, and look at its raw map. You should see broad hills (fluorescence) and thin diagonal lines (scatter).
            3. Go through at least one sample of every group.
            4. Press Next: correct.
            ## What the findings mean
            - Samples have no matching absorbance: the names differ. Give both files the same code. The inner filter correction is applied to all samples or to none.
            - Absorbance near 700 nm is above 0.02: particles or an offset. The baseline correction removes a constant offset. Filtering is better.
            - The detector was probably saturated: many cells have exactly the same highest value. If that is outside the scatter lines, dilute and measure again.
            - Jump in the last few nm of the scan: an export or measuring fault. The last 3 nm are left out for all samples.
            - Different wavelength grids: the samples are interpolated to the range they share.
            - Rows and columns may be swapped: emission must be in the first column.
            """),

        new("correct", "Step 3: Correct", """
            Raw EEMs hold more than fluorescence. This step removes the rest. The corrections run in this order:
            1. Absorbance: the blank spectrum is subtracted if there is one, then the baseline.
            2. Blank EEM: subtracted from every sample.
            3. Inner filter: the light that the sample absorbs itself is corrected.
            4. Raman units and dilution factor.
            5. Scatter bands are cut out: 1st and 2nd order Rayleigh, 1st and 2nd order Raman.
            6. The impossible region, where excitation is above emission, is removed.
            7. Cut bands are bridged from both sides by shape-preserving cubic interpolation.
            8. Values below zero are treated.
            ## How to use the page
            1. Leave the standard settings for the first run.
            2. Press Apply corrections.
            3. Choose a sample. The pictures show the map after every correction. Grey cells hold no value.
            4. Look for thin diagonal ridges in the last picture. If you see one, widen that band by 2 to 3 nm and apply again.
            5. Read the correction log. It says how much of the data each correction touched. The same table is in the report.
            6. Press Next: find components.
            ## Absorbance settings
            {settings:AbsBaseline,AbsBaseFrom,AbsBaseTo,PathLengthCm}
            ## Blank, inner filter and Raman settings
            {settings:SubtractBlank,BlankFirst,InnerFilter,RamanNormalise,RamanEx,RamanFrom,RamanTo}
            ## Scatter settings
            {settings:RemoveScatter,Rayleigh1,Rayleigh1Fix,Raman1,Raman1Fix,Rayleigh2,Rayleigh2Fix,Raman2,Raman2Fix}
            ## Impossible region and negative values
            {settings:Impossible,Negatives}
            ## Range and fitting
            {settings:ExMin,ExMax,EmMin,EmMax,EmStep,EmAverage,NormaliseSamples}
            ## Good to know
            - Interpolated cells are estimates and not measurements. Never read a peak that lies inside a bridged band, and name the bridged bands in your paper.
            - A band is only bridged where there is signal on both sides. The rest stays empty. PARAFAC can handle empty cells.
            - Wavelengths at the ends of the scan that hold no data after the corrections are left out of the model. The correction log shows the range that is used.
            - Some instruments store a point every 0.1 nm. A new project then sets Emission step to 5 nm by itself. In an older project, set it yourself. The fit is then many times faster, and the average still uses every measured point.
            """),

        new("indices", "Optical indices", """
            This page lists the indices of every sample. They come from the corrected EEM and the corrected absorbance, and they do not depend on the PARAFAC model.
            1. Run the Correct step first.
            2. Read the Remark column before you use a value. It says when a signal is weak (below 3 times the noise) or why a cell is empty (not above the noise, or not measured).
            3. Press Save as Excel to use the table elsewhere. The report holds it too.
            An empty cell is not an error. It means that the wavelengths were not measured, or that the signal was too close to zero to divide by. E4:E6 is often empty, because natural samples hardly absorb at 665 nm.
            The limits below are rules of thumb from natural waters. They need not hold for compost, biochar, wastewater or other materials.
            ## Settings on this page
            {settings:IndexWindow,MinSlopeR2}
            ## What each index means
            {indices}
            """),

        new("model", "Step 4: Find components", """
            The app fits a model for every number of components in the range, and tests each one.
            1. Set the range. 2 to 6 is a good start.
            2. Press Fit and test all.
            3. Read the suggestion and its reasons.
            4. Compare the rows of the test table. Green passes your rules, red does not.
            5. Look at the maps and spectra. Smooth curves with one emission peak are a good sign.
            6. Choose another number below the table if you have a reason to, and explain it in your paper.
            7. Press Next: validate.
            ## The tests
            - Explained %: how much of the signal the model describes. It always rises with more components, so it cannot decide alone.
            - RMSE: the typical difference between data and model, in the unit of the data. MAE is the mean difference. Both always fall with more components.
            - RMSE of left-out samples: the spectra come from one half of the samples and are tested on the other half. If this error stops falling, the extra component does not help with new samples.
            - Gain %: how much of the remaining variation the last component removed. A small gain means that it adds little.
            - Core consistency %: how well the data follow the PARAFAC structure. It often falls sharply when there is one component too many.
            - AB vs CD, AC vs BD, AD vs BC: split-half tests. The samples are divided into four parts, and the model is fitted to different halves. A real component appears in both.
            - Splits passed: the same tests with the samples divided in other ways. 20 of 20 is firm, and at least 80 % is needed. The app stops trying when a model can no longer reach that. A model that passes in only some of them passed by luck, and is not suggested. A dash means that this was not needed for the suggestion, or that the model already failed another test.
            - Twin similarity: two components that are almost the same mean one component too many.
            - Needles: real fluorescence is broad. A component with one sharp point is an artefact, even when every test passes. Such a model is not suggested.
            ## If no model passes
            Look for outliers first, then for leftover scatter, then add samples.
            ## Range and fit
            {settings:MinComponents,MaxComponents,Starts,MaxIterations,Tolerance}
            ## Rules for the tests
            {settings:RequireCore,MinCoreConsistency,MinSplitsPassed,MatchThreshold,SplitBy,SplitStarts,SplitSeed,SplitRepeats,MinGain,MaxTwinSimilarity}
            """),

        new("validate", "Step 5: Validate", """
            This step tests the model you chose more deeply.
            1. Press Validate, and read every amber line.
            2. Go through the pictures in the order below.
            3. If something is wrong, go back: remove a faulty sample in Files, widen a band in Correct, or choose fewer components.
            4. Press Next: report.
            ## The pictures
            - Spectra: solid lines are the model. The band around them comes from the bootstrap. A narrow band means a firm component.
            - Split halves: thin lines come from the halves, thick lines from all samples. They should lie on top of each other.
            - Influence of each sample: a sample with high leverage pulls the model towards itself. A sample with a large residual is not described well.
            - Error of each sample: RMSE, unexplained signal and largest error. The poorest fit comes first.
            - Residual: data minus model for one sample. It should look like noise. A red peak means signal that no component describes. A red peak next to a blue trough means that components do not fit well.
            - Influence of each wavelength: leverage far above the rest marks a wavelength that steers the model. It is often noisy, or has leftover scatter.
            - Sensitivity table: similarity of each component after one correction choice was changed. 0.95 or more is safe. A lower value means that the component depends on that choice. Report it.
            ## Outliers
            Remove a sample only when you can give a reason, such as a measuring error, and report it. An unusual sample may also be your most interesting one.
            ## Published models
            Put models from openfluor.org into the Library folder of the project. The app then lists components with the same spectra. 0.95 or more in both excitation and emission counts as a match.
            ## Settings on this page
            {settings:StabilityRuns,Sensitivity}
            """),

        new("report", "Step 6: Report", """
            1. Press Write report. A new folder with the date and time is made in Results. Older reports are never overwritten.
            2. Press Open report to read it in your browser.
            3. Press Save as PDF to get report.pdf, for sharing and printing. The app uses the Edge browser of Windows for this, on your own computer.
            4. Press Save as Word to get report.docx, which you can edit. All charts, tables and headings are in it.
            Both files are stored in the folder of this report and open when they are ready. Tables with many columns are on pages in landscape. If a file is still open in another program, close it before you save it again.
            ## What is in the folder
            - report.html: all charts, tables, tests and explanations, a methods text, references and a checklist of points that reviewers ask about.
            - report.pdf and report.docx: the same report, after you pressed the buttons for them.
            - all_tables.xlsx: every table as a sheet of one Excel file. The same tables are there as CSV files.
            - methods.txt: a methods section with your real settings. Edit it to your own style.
            - charts: every chart as an SVG file. SVG stays sharp at any size.
            - corrected_eems: the corrected EEM of every sample, for other programs.
            - openfluor.txt: your model, ready to upload to openfluor.org. Uploading is your own choice, and the app never sends anything.
            ## Reading Fmax
            Fmax is the highest fluorescence of a component in a sample, in Raman units if you used them. Compare one component between samples. Do not compare C1 with C2 as concentrations, because each fluorophore shines with a different strength.
            """),

        new("figures", "3D and figures", """
            This page draws components and samples as a 3D surface, a 3D wireframe or a 2D map for your paper.
            1. Choose what to draw: components, corrected samples or raw samples. Then choose the item.
            2. Drag the picture to turn it.
            3. Open a group of settings below the picture and change what you like: colours, axes, tick steps, titles, fonts, line widths, contour lines.
            4. Set the width in cm and the resolution in dpi.
            5. Press Save this figure, or Save all in this list.
            - Many journals ask for 300 dpi for colour images and 600 to 1000 dpi for line drawings, about 8.5 cm wide for one column and 17.5 cm for two. Check the rules of your journal.
            - Viridis can be read by people who are colour-blind, and in grey print. Rainbow scales such as Turbo cannot.
            - Use the same scale for figures that readers will compare. Set Intensity from and to.
            - Standard look brings all figure settings back.
            """),

        new("paper", "Before you publish", """
            - Say how samples were filtered, stored and diluted, and which instrument settings were used.
            - Say that the instrument spectra were corrected, and how.
            - Name every correction, the width of every scatter band, and what was interpolated. The methods text does this for you.
            - Give the number of samples, the wavelength range, the number of random starts and the split-half result.
            - Name the samples you removed, and why.
            - Show the spectra of every component, and compare them with published models.
            - Call a component protein-like or humic-like. PARAFAC does not identify a chemical compound.
            """),

        new("trouble", "Problems and answers", """
            - The app says that there is no sample: open Files, and check that the type is Sample and that Use is ticked.
            - A blank was taken for a sample: change its type to Blank. The choice is kept.
            - The inner filter correction was skipped: at least one sample has no absorbance. The Check data step lists the names.
            - Raman normalisation was skipped: there is no water Raman scan, and no blank with a 350 nm line.
            - Many negative values (below zero): the blank is from another day, or was stronger than the samples. Check it in Files.
            - No number of components is suggested: remove real outliers, widen the scatter bands, or add samples.
            - A component has a jagged spectrum: use an emission step of 2 to 5 nm, or fewer components.
            - A component sits at the edge of the range: widen the range, or read its position with care.
            - The app says that the files or settings were changed: the results on screen belong to the old settings. Run that step again, or press Run everything.
            - The PDF cannot be made: it needs Microsoft Edge or Chrome. Open the report, press Ctrl+P and choose Save as PDF.
            - The window is too bright or too dark: use the Dark mode switch at the bottom right, or press F9. On the About page you can also let the app follow Windows. Saved figures and reports always stay white.
            - The calculation is slow: use an emission step of 5 nm and fewer random starts while you explore. Go back to 20 starts for the final run.
            - I want to start again: change the settings and run again. Your raw files are untouched, and every report has its own folder.
            """),

        new("words", "Words used in this app", """
            - EEM: excitation-emission matrix. A map of fluorescence for every pair of excitation and emission wavelengths.
            - Component: a signal with fixed spectra whose strength changes from sample to sample.
            - Fmax: the highest fluorescence of a component in a sample.
            - Rayleigh scatter: light that bounces back with the same wavelength. The 2nd order appears at twice the wavelength.
            - Raman scatter: light scattered by water at a slightly longer wavelength.
            - Inner filter effect: a coloured sample absorbs part of the light, so fluorescence looks too weak.
            - R.U.: Raman units. Fluorescence divided by the area of the water Raman peak.
            - Loading: the excitation or emission spectrum of a component.
            - Leverage: how strongly one sample or wavelength pulls the model.
            - Residual: what is left when the model is subtracted from the data.
            - Tucker congruence (TCC): similarity of two spectra. 1 means the same shape.
            - Bootstrap: fitting again with randomly drawn samples to see how much the result changes.
            """),
    ];

    /// <summary>A chapter as single lines, with the settings and indices written out.</summary>
    public static List<HelpLine> Lines(HelpTopic topic)
    {
        var lines = new List<HelpLine>(); string head = "";
        foreach (string l in topic.Text.Split('\n').Select(l => l.Trim()).Where(l => l != ""))
            if (l.StartsWith("## ")) lines.Add(new('#', "", head = l[3..], head));
            else if (l.StartsWith("{settings:")) foreach (string k in l[10..^1].Split(',')) lines.Add(new('-', Settings[k].Label, Settings[k].Tip, head));
            else if (l == "{indices}") foreach (var q in Indices.All) lines.Add(new('-', q.Name, $"{q.Formula}. {q.Reading}.{(q.Source == "" ? "" : $" ({q.Source})")}", head));
            else if (l.StartsWith("- ")) { int c = l.IndexOf(": "); lines.Add(c is > 0 and < 70 ? new('-', l[2..c], l[(c + 2)..], head) : new('-', "", l[2..], head)); }
            else if (char.IsDigit(l[0]) && l.IndexOf(". ") is > 0 and < 3 and var d) lines.Add(new('1', l[..(d + 1)], l[(d + 2)..], head));
            else lines.Add(new(' ', "", l, head));
        return lines;
    }

    /// <summary>Lines that hold every word of the question. If there are none, the lines that hold the most words. Best chapters come first.</summary>
    public static List<(HelpTopic Topic, List<HelpLine> Lines)> Search(string question, HelpTopic[]? topics = null)
    {
        var words = Words(question); if (words.Length == 0) return [];
        var hits = new List<(HelpTopic Topic, HelpLine Line, int Found, int Strong)>();
        foreach (var t in topics ?? Topics) foreach (var l in Lines(t))
        {
            string own = l.Label + " " + l.Text; int inLine = words.Count(w => Has(own, w)); if (inLine == 0) continue;
            string all = own + " " + l.Head + " " + t.Title; hits.Add((t, l, words.Count(w => Has(all, w)), words.Count(w => Has(l.Label, w)) + (l.Kind == '#' ? 1 : 0)));
        }
        if (hits.Count == 0) return []; int most = hits.Max(h => h.Found);
        return [.. hits.Where(h => h.Found == most).GroupBy(h => h.Topic).OrderByDescending(g => words.Count(w => Has(g.Key.Title, w))).ThenByDescending(g => g.Max(h => h.Strong)).ThenByDescending(g => g.Count()).Select(g => (g.Key, g.Select(h => h.Line).ToList()))];
        static bool Has(string text, string w) => text.Contains(w, StringComparison.OrdinalIgnoreCase);
    }

    static readonly string[] Small = ["a", "an", "the", "to", "of", "in", "is", "are", "do", "does", "how", "what", "why", "i", "my", "and", "or", "for", "can", "it"];
    /// <summary>The words that count in a question. A plural s is dropped, so that "blanks" also finds "blank".</summary>
    public static string[] Words(string question) => [.. question.Split([' ', ',', '?', '!', ';', '"'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(w => !Small.Contains(w.ToLowerInvariant())).Select(w => w.Length > 4 && w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1] : w).Distinct(StringComparer.OrdinalIgnoreCase)];
}
