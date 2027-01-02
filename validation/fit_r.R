# Fits the demo data in R, independently of PARAFAC Studio.
#
#   Rscript fit_r.R <demo folder> <output folder> app
#   Rscript fit_r.R <demo folder> <output folder> raw
#
# "app" = the corrected EEMs that PARAFAC Studio exported, fitted with multiway.
# "raw" = the raw demo files, corrected and fitted with staRdom, the usual R package for PARAFAC of EEMs.
suppressPackageStartupMessages({ library(multiway); library(staRdom); library(parallel) })
arg <- commandArgs(TRUE); demo <- arg[1]; out <- arg[2]; part <- arg[3]; dir.create(out, FALSE, TRUE)
comps <- 2:6; cores <- max(1, min(7, detectCores() %/% 2 - 1)); maxit <- 2500; ctol <- 1e-8; nonneg <- rep("nonneg", 3)   # the limits of staRdom
save <- function(m, rows, file) { m <- as.matrix(m); dimnames(m) <- list(rows, seq_len(ncol(m)) - 1); write.csv(m, file.path(out, file)) }
unit <- function(m) sweep(m, 2, sqrt(colSums(m^2)), "/")
tcc <- function(x, y) crossprod(unit(x), unit(y))
# lowest similarity of two models in excitation and emission, with the components paired one by one
pairs <- function(p, q) {
  e <- tcc(p$B, q$B); x <- tcc(p$C, q$C); s <- e * x; low <- c(1, 1)
  for (i in seq_len(nrow(s))) { at <- arrayInd(which.max(s), dim(s)); low <- pmin(low, c(x[at], e[at])); s[at[1], ] <- -1; s[, at[2]] <- -1 }
  low
}
metrics <- splits <- NULL
add <- function(data, r, explained, core, res) metrics <<- rbind(metrics, data.frame(data, components = r, explained, core, rmse = sqrt(mean(res^2, na.rm = TRUE)), mae = mean(abs(res), na.rm = TRUE)))
rebuild <- function(a, b, c) { m <- a %*% t(krprod(c, b)); array(m, c(nrow(a), nrow(b), nrow(c))) }

# core consistency: corcondia() takes no gaps, so they are filled with the model
core <- function(y, f) { m <- rebuild(f$A, f$B, f$C); y[is.na(y)] <- m[is.na(y)]; corcondia(y, structure(list(A = f$A, B = f$B, C = f$C, D = NULL), class = "parafac")) }

if (part == "app") {
# ------------------------------------------------ the app's corrected data, multiway
files <- sort(Sys.glob(file.path(tail(Sys.glob(file.path(demo, "Results", "*components")), 1), "corrected_eems", "S*.csv")))
d <- lapply(files, function(f) as.matrix(read.csv(f, row.names = 1, check.names = FALSE, na.strings = c("NaN", "NA", ""))))
em <- as.numeric(rownames(d[[1]])); ex <- as.numeric(colnames(d[[1]]))
x <- aperm(simplify2array(d), c(3, 1, 2)); norm <- sqrt(apply(x^2, 1, sum, na.rm = TRUE)) / 50; y <- x / norm   # 50 brings the values near 1, as in staRdom. With very small values multiway needs more than ten times as many rounds.
few <- apply(is.finite(y), 2:3, sum) <= 16; for (i in seq_len(32)) y[i, , ][few] <- NA
# multiway wants at least one value in every row, which is so here
quarter <- lapply(1:4, function(q) seq(q, 32, 4)); halves <- list("AB vs CD" = list(1:2, 3:4), "AC vs BD" = list(c(1, 3), c(2, 4)), "AD vs BC" = list(c(1, 4), 2:3))
jobs <- c(lapply(comps, function(r) list(r = r, rows = 1:32, n = 6)),
          unlist(lapply(comps, function(r) lapply(halves, function(h) lapply(h, function(q) list(r = r, rows = sort(unlist(quarter[q])), n = 4)))), FALSE) |> unlist(FALSE) |> unname())
cl <- makeCluster(cores); invisible(clusterEvalQ(cl, library(multiway))); clusterExport(cl, c("y", "nonneg", "maxit", "ctol")); clusterSetRNGStream(cl, 1)
fits <- parLapplyLB(cl, jobs, function(j) { f <- parafac(y[j$rows, , ], j$r, nstart = j$n, const = nonneg, maxit = maxit, ctol = ctol, verbose = FALSE); f }, chunk.size = 1)
stopCluster(cl)
for (i in seq_along(comps)) {
  f <- fits[[i]]; a <- f$A * norm; add("app", comps[i], 100 * (1 - sum((y - rebuild(f$A, f$B, f$C))^2, na.rm = TRUE) / sum(y^2, na.rm = TRUE)), core(y, f), ifelse(is.na(y), NA, x - rebuild(a, f$B, f$C)))
  for (n in 1:3) { at <- length(comps) + 6 * (i - 1) + 2 * (n - 1); p <- pairs(fits[[at + 1]], fits[[at + 2]]); splits <- rbind(splits, data.frame(data = "app", components = comps[i], test = names(halves)[n], min_ex = p[1], min_em = p[2], passed = min(p) >= .95)) }
}
f <- fits[[which(comps == 4)]]; save(f$B, em, "r_app_em.csv"); save(f$C, ex, "r_app_ex.csv"); save(sweep(f$A * norm, 2, apply(f$B, 2, max) * apply(f$C, 2, max), "*"), sub(".csv", "", basename(files)), "r_app_fmax.csv")
} else {
# ------------------------------------------------ raw files, staRdom
work <- tempfile("demo"); dir.create(work)
absorb <- absorbance_read(file.path(demo, "Absorbance", "absorbance_all.csv"), cores = 1); absorb <- abs_blcor(absorb, wlrange = c(690, 700))
days <- lapply(1:2, function(k) {
  at <- file.path(work, paste0("Day", k)); dir.create(at); file.copy(Sys.glob(file.path(demo, "Samples", paste0("Day", k), "*.csv")), at); file.copy(file.path(demo, "Blanks", paste0("Day", k), "milliQ.csv"), at)
  e <- eem_read_csv(at); blank <- eem_extract(e, "milliQ", keep = TRUE, verbose = FALSE)
  e <- eem_remove_blank(e, blank); e <- eem_extract(e, "milliQ", verbose = FALSE)
  e <- eem_ife_correction(e, absorb, cuvl = 1)
  r <- read.csv(file.path(demo, "Raman", paste0("Day", k), "raman350.csv")); r <- r[r[[1]] >= 371 & r[[1]] <= 428, ]; n <- nrow(r)
  eem_raman_normalisation2(e, blank = sum(diff(r[[1]]) * (r[[2]][-1] + r[[2]][-n]) / 2) - (r[[2]][1] + r[[2]][n]) / 2 * 57)
})
eem <- do.call(c, days); class(eem) <- "eemlist"
eem <- eem_rem_scat(eem, remove_scatter = rep(TRUE, 4), remove_scatter_width = c(12, 12, 15, 15))
eem <- eem_range(eem, ex = c(250, 450), em = c(300, 600)); eem <- lapply(eem, function(e) { e$x[outer(e$em, e$ex, "<")] <- NA; e$x[!is.na(e$x) & e$x < 0] <- 0; e }); class(eem) <- "eemlist"
cat("staRdom:", length(eem), "EEMs,", round(100 * mean(is.na(eem[[1]]$x)), 1), "% of the cells left out\n")
x <- aperm(simplify2array(lapply(eem, function(e) e$x)), c(3, 1, 2)); names <- sapply(eem, function(e) e$sample)
pf <- eem_parafac(eem, comps, maxit = maxit, normalise = TRUE, const = nonneg, nstart = 6, ctol = ctol, cores = cores)
for (i in seq_along(comps)) {
  f <- pf[[i]]; norm <- sqrt(apply(x^2, 1, sum, na.rm = TRUE)); plain <- norm2A(f)
  m <- rebuild(plain$A, plain$B, plain$C); res <- ifelse(is.na(x), NA, x - m); scaled <- res / norm
  add("raw", comps[i], 100 * (1 - sum(scaled^2, na.rm = TRUE) / sum((x / norm)^2, na.rm = TRUE)), core(x / norm, list(A = plain$A / norm, B = plain$B, C = plain$C)), res)   # staRdom divides by the standard deviation, so the amounts are brought to the same scale first
}
for (r in comps) {
  # The similarities are calculated here from the spectra, because the table of splithalf_tcc() in staRdom 1.1.32 has excitation and emission the other way round.
  sh <- splithalf(eem, r, normalise = TRUE, nstart = 6, cores = cores, maxit = maxit, ctol = ctol)
  for (h in c("AB vs CD", "AC vs BD", "AD vs BC")) { p <- pairs(sh[[substr(h, 1, 2)]][[1]], sh[[substr(h, 7, 8)]][[1]]); splits <- rbind(splits, data.frame(data = "raw", components = r, test = h, min_ex = p[1], min_em = p[2], passed = min(p) >= .95)) }
}
f <- norm2A(pf[[which(comps == 4)]]); save(f$B, as.numeric(rownames(f$B)), "r_raw_em.csv"); save(f$C, as.numeric(rownames(f$C)), "r_raw_ex.csv")
save(sweep(f$A, 2, apply(f$B, 2, max) * apply(f$C, 2, max), "*"), names, "r_raw_fmax.csv")
}
write.csv(metrics, file.path(out, paste0("r_metrics_", part, ".csv")), row.names = FALSE); write.csv(splits, file.path(out, paste0("r_splits_", part, ".csv")), row.names = FALSE)
print(metrics); print(splits); cat("multiway", as.character(packageVersion("multiway")), " staRdom", as.character(packageVersion("staRdom")), "\n")
