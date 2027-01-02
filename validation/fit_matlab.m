function fit_matlab(demo, out)
% Fits the demo data in MATLAB with the drEEM toolbox, independently of PARAFAC Studio.
%
%   matlab -batch "addpath('validation'); fit_matlab('<demo folder>', '<output folder>')"
%
% "app" = the corrected EEMs that PARAFAC Studio exported, fitted with drEEM.
% "raw" = the raw demo files, corrected and fitted with drEEM.
% Needs the drEEM toolbox (tested with 2.26.9) and the Statistics Toolbox.
if ~isfolder(out), mkdir(out); end
comps = 2:6; metrics = {}; splits = {}; tests = ["AB vs CD", "AC vs BD", "AD vs BC"];
sets = {"app", from_app(demo); "raw", from_raw(demo)};
for s = 1:2
    name = sets{s, 1}; d = sets{s, 2}; x = d.X; norm = sqrt(sum(x.^2, [2 3], "omitnan")); y = x ./ norm;
    y(:, squeeze(sum(isfinite(y), 1)) <= 16) = NaN; d.X = y;
    quarter = mod(0:31, 4) + 1; pick = {[1 2], [3 4], [1 3], [2 4], [1 4], [2 3]};
    fit = @(q, starts) drEEMtoolbox.fitparafac(q, "fitoverall", f = comps, starts = starts, convergence = 1e-8, maxIteration = 5000, consoleoutput = "none");
    d = fit(d, 6); half = cell(1, 6);
    for h = 1:6, half{h} = fit(drEEMtoolbox.subdataset(d, outSample = ~ismember(quarter, pick{h})), 4); end
    for r = comps
        m = d.models(r); [A, B, C] = m.loads{:}; res = (y - reshape(A * kr(C, B)', size(y))) .* norm; res = res(isfinite(res));
        metrics(end + 1, :) = {name, r, 100 * (1 - sum((y - reshape(A * kr(C, B)', size(y))).^2, "all", "omitnan") / sum(y.^2, "all", "omitnan")), m.core, sqrt(mean(res.^2)), mean(abs(res))}; %#ok<AGROW>
        for t = 1:3
            low = pairs(loads(half{2 * t - 1}, r), loads(half{2 * t}, r));          % NaN when no start converged
            splits(end + 1, :) = {name, r, tests(t), low(1), low(2), min(low) >= .95}; %#ok<AGROW>
        end
        if r == 4
            save_table(B, d.Em, "em"); save_table(C, d.Ex, "ex"); save_table(A .* norm .* max(B) .* max(C), string(d.filelist), "fmax");
        end
    end
end
metrics = cell2table(metrics, VariableNames = ["data", "components", "explained", "core", "rmse", "mae"]); splits = cell2table(splits, VariableNames = ["data", "components", "test", "min_ex", "min_em", "passed"]);
splits.passed = string(splits.passed);
writetable(metrics, fullfile(out, "matlab_metrics.csv")); writetable(splits, fullfile(out, "matlab_splits.csv")); disp(metrics); disp(splits); disp("drEEM " + string(drEEMtoolbox.version) + ", MATLAB " + version)

    function save_table(m, rows, what)
        writetable([table(rows, VariableNames = "row"), array2table(m, VariableNames = string(0:size(m, 2) - 1))], fullfile(out, "matlab_" + name + "_" + what + ".csv"));
    end
end

function d = from_app(demo)
    f = dir(fullfile(demo, "Results", "*components")); f = dir(fullfile(f(end).folder, f(end).name, "corrected_eems", "S*.csv")); [~, o] = sort({f.name}); f = f(o);
    for i = 1:numel(f), q = readmatrix(fullfile(f(i).folder, f(i).name)); x(i, :, :) = q(2:end, 2:end); end %#ok<AGROW>
    d = dataset(x, q(1, 2:end), q(2:end, 1), {f.name}); d.status = drEEMstatus.change(d.status, "scatterTreatment", "applied by instrument software"); d.status = drEEMstatus.change(d.status, "IFEcorrection", "applied by instrument software");
end

function d = from_raw(demo)
    a = readmatrix(fullfile(demo, "Absorbance", "absorbance_all.csv"));
    for i = 1:32
        day = "Day" + (1 + (i > 16)); names{i} = sprintf('S%02d', i); %#ok<AGROW>
        q = readmatrix(fullfile(demo, "Samples", day, names{i} + ".csv")); x(i, :, :) = q(2:end, 2:end); %#ok<AGROW>
        b = readmatrix(fullfile(demo, "Blanks", day, "milliQ.csv")); w(i, :, :) = b(2:end, 2:end); %#ok<AGROW>
    end
    a = a(~isnan(a(:, 1)), :);
    d = dataset(x, q(1, 2:end), q(2:end, 1), names); water = dataset(w, q(1, 2:end), q(2:end, 1), names);
    d.absWave = a(:, 1); d.abs = a(:, 2:end)'; d.status = drEEMstatus.change(d.status, "absorbanceUnit", "absorbance per cm");
    d = drEEMtoolbox.processabsorbance(d, correctBase = true, baseWave = [690 700], plot = false);
    d = drEEMtoolbox.subtractblanks(d, water, plot = false);
    d = drEEMtoolbox.ifecorrection(d, plot = false);
    d = drEEMtoolbox.ramancalibration(d, water, iStart = 371, iEnd = 428, plot = false);      % from the water EEM, every 4 nm
    o = drEEMtoolbox.handlescatter("options"); o.ray1 = [15 15]; o.ram1 = [12 12]; o.ray2 = [15 15]; o.ram2 = [12 12]; o.d2zero = 1000; o.plot = false;
    d = drEEMtoolbox.handlescatter(d, o);
    x = d.X; x(:, d.Em < d.Ex') = NaN; d.X = x;                                              % emission below excitation is left out, not set to 0
    d = drEEMtoolbox.subdataset(d, outEm = (d.Em < 300 | d.Em > 600)', outEx = (d.Ex < 250 | d.Ex > 450)');
end

function d = dataset(x, ex, em, names)
    d = drEEMdataset.create; d.X = x; d.Ex = ex(:); d.Em = em(:); d.nEx = numel(ex); d.nEm = numel(em); d.nSample = size(x, 1); d.i = (1:d.nSample)';
    d.filelist = erase(names(:), ".csv"); d.metadata = table(d.i, VariableNames = "i"); d.toolboxOptions.plotByDefault = false;
end

function k = kr(c, b), k = zeros(size(b, 1) * size(c, 1), size(b, 2)); for f = 1:size(b, 2), k(:, f) = kron(c(:, f), b(:, f)); end, end

function p = loads(d, r), p = {}; if numel(d.models) >= r, p = d.models(r).loads; end, end

function low = pairs(p, q)
% lowest similarity in excitation and emission, with the components paired one by one
    if isempty(p) || isempty(q) || isempty(p{2}) || isempty(q{2}), low = [NaN NaN]; return, end
    u = @(m) m ./ vecnorm(m); e = u(p{2})' * u(q{2}); x = u(p{3})' * u(q{3}); s = e .* x; low = [1 1];
    for i = 1:size(s, 1), [~, at] = max(s(:)); [a, b] = ind2sub(size(s), at); low = min(low, [x(at), e(at)]); s(a, :) = -1; s(:, b) = -1; end
end
