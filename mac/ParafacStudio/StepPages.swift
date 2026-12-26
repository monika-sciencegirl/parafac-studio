import SwiftUI

struct StepPage: View {
    @Environment(AppModel.self) private var model
    let state: ProjectState
    let step: StepState
    @State private var asking = false

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                PageHead(title: step.name, summary: step.id.summary, chapter: step.id.rawValue) { buttons }
                if step.outdated { OutdatedNote() }
                tiles
                if step.id != .files || !state.files.isEmpty { SettingsCard(step.id.rawValue) }
                if step.id == .files && state.files.isEmpty { EmptyProject(folder: state.folder) }
                else if step.findings.isEmpty {
                    ContentUnavailableView("Not run yet", systemImage: step.id.symbol, description: Text("Run this step, or press Run Everything to do all six.")).frame(maxWidth: .infinity, minHeight: 260).card()
                } else { FindingList(findings: step.findings) }
                if step.id == .files {
                    if !state.files.isEmpty { Section(title: "Files in this project", note: "Dilution = final volume / volume of sample, 1 when undiluted. For amounts, and for quenching with a metal, enter it for every sample. In a titration, include the added metal solution.") { FileTable(files: state.files) } }
                    ForEach(state.notes, id: \.self) { Text($0).font(.callout).foregroundStyle(.secondary) }
                }
                if step.done { results }
            }
            .dropDestination(for: URL.self) { urls, _ in
                guard step.id == .files, model.working == nil, !urls.isEmpty else { return false }
                model.add(urls); return true
            }
            .padding(28).frame(maxWidth: 1120, alignment: .leading).frame(maxWidth: .infinity)
        }
        .background(Color.page)
        .confirmationDialog("Leave out \(state.outliers.joined(separator: ", "))?", isPresented: $asking) {
            Button("Leave Out and Run Again") { model.leaveOutAndRunAgain() }
        } message: { Text("Do this only if you have a reason, such as a measuring error. You can tick them again in the Files step.") }
    }

    /// The numbers to see first.
    @ViewBuilder private var tiles: some View {
        if step.id == .files {
            HStack(spacing: 12) {
                ForEach([(FileKind.sample, "Samples"), (.blank, "Blanks"), (.absorbance, "Absorbance"), (.raman, "Raman scans")], id: \.0) { kind, title in
                    Tile(title: title, value: "\(state.files.filter { $0.include && $0.kind == kind }.count)")
                }
            }
        } else if step.done, [.model, .validate, .report].contains(step.id), let m = state.models.first(where: { $0.components == state.selected }) {
            HStack(spacing: 12) {
                Tile(title: m.components == state.recommended ? "Components (suggested)" : "Components", value: "\(m.components)")
                Tile(title: "Explained", value: number(m.explained, 2) + " %")
                Tile(title: "Split-half tests passed", value: m.splits == 0 ? "–" : "\(m.splitsPassed) of \(m.splits)")
                Tile(title: "Core consistency", value: (m.coreConsistency ?? 0) < 0 ? "below 0" : number(m.coreConsistency, 0) + " %")
            }
        }
    }

    @ViewBuilder private var buttons: some View {
        switch step.id {
        case .files:
            Button("Scan Folder") { model.rescan() }
            if !state.files.isEmpty {
                Menu("Add Files…") {
                    Button("Detect Type…") { model.pickFiles() }
                    Divider()
                    Button("Samples…") { model.pickFiles(as: .sample) }; Button("Blanks…") { model.pickFiles(as: .blank) }
                    Button("Absorbance…") { model.pickFiles(as: .absorbance) }; Button("Raman Scans…") { model.pickFiles(as: .raman) }
                } primaryAction: { model.pickFiles() }
                Button("Next: Check Data") { model.run(.check) }.buttonStyle(.borderedProminent).disabled(!state.hasSamples)
            }
        case .check: again("Check Again"); next("Next: Correct", .correct)
        case .correct: again("Apply Corrections"); next("Next: Find Components", .model)
        case .model: again("Fit and Test All"); next("Next: Validate", .validate)
        case .validate: again("Validate"); next("Next: Report", .report)
        case .report:
            again("Write Report")
            if let folder = state.reportFolder {
                let report = URL(filePath: folder).appending(path: "report.html")
                Button("Save as PDF") { model.savePdf() }
                Button("Save as Word") { model.saveWord() }
                Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([report]) }
                Button("Open Report") { NSWorkspace.shared.open(report) }.buttonStyle(.borderedProminent)
            }
        }
    }
    private func again(_ title: String) -> some View { Button(title) { model.run(step.id) } }
    @ViewBuilder private func next(_ title: String, _ id: StepID) -> some View { if step.done { Button(title) { model.run(id) }.buttonStyle(.borderedProminent) } }

    @ViewBuilder private var results: some View {
        switch step.id {
        case .files: EmptyView()
        case .check: Section(title: "Raw data") { SampleChart(name: "raw", samples: state.samples) }
        case .correct:
            Section(title: "What each correction did", note: "Every picture shows the sample after one more correction. Grey cells hold no value.") { SampleChart(name: "stages", samples: state.samples) }
            Section(title: "Correction log") {
                Grid(alignment: .topLeading, horizontalSpacing: 24, verticalSpacing: 10) {
                    ForEach(Array(state.audit.enumerated()), id: \.offset) { i, a in
                        if i > 0 { Divider() }
                        GridRow { Text(a.step).fontWeight(.medium); Text(a.method); Text(a.extent).foregroundStyle(.secondary) }
                    }
                }
                .textSelection(.enabled)
                Button("Optical Indices") { model.page = .indices }
            }
        case .model:
            Section(title: "Compare the models", note: "Press Use to go on with another number of components.") { ModelTable(state: state) }
            if let table = state.errors { Section(title: "Error of each model", note: state.errorNote) { TextTable(data: table) } }
            Section(title: "Tests") { ChartView(name: "diagnostics") }
            Section(title: "Components") { ChartView(name: "components") }
            Section(title: "Spectra") { ChartView(name: "spectra") }
        case .validate:
            if !state.matches.isEmpty { Section(title: "Published models with the same spectra") { ForEach(state.matches, id: \.self) { Text($0).textSelection(.enabled) } } }
            Section(title: "Spectra") { ChartView(name: "spectra") }
            Section(title: "Influence of each sample") {
                ChartView(name: "influence")
                if !state.outliers.isEmpty { Button("Leave Out Flagged Samples and Run Again…") { asking = true }.disabled(model.working != nil) }
            }
            if state.models.first(where: { $0.components == state.selected })?.splits ?? 0 > 0 { Section(title: "Split halves", note: "Thin lines come from the halves, thick lines from all samples.") { ChartView(name: "splits") } }
            Section(title: "Residual of each sample", note: "The residual should look like noise. A red peak means signal that no component describes. The sample with the poorest fit is shown first.") { SampleChart(name: "residual", samples: state.samples, sample: state.poorest) }
            if let table = state.sampleErrors { Section(title: "Error of each sample", note: "The poorest fit comes first.") { DisclosureGroup("Show all \(table.rows.count) samples") { TextTable(data: table).padding(.top, 8) } } }
            Section(title: "Influence of each wavelength") { ChartView(name: "wavelengths") }
            if let table = state.sensitivity { Section(title: "Sensitivity to the correction choices", note: "Similarity of each component after one choice was changed. 0.95 or more is safe.") { TextTable(data: table) } }
        case .report:
            Section(title: "Amount of each component") { ChartView(name: "fmax") }
            HStack(spacing: 14) {
                if !state.saved.isEmpty { Text("Also saved in the folder of the report: \(state.saved.joined(separator: " and "))").foregroundStyle(.secondary) }
                Link("Go to openfluor.org", destination: URL(string: "https://openfluor.org")!)
            }
        }
    }
}

/// Shown instead of the file table while a project holds no data.
struct EmptyProject: View {
    @Environment(AppModel.self) private var model
    let folder: String
    var body: some View {
        VStack(spacing: 14) {
            Image(systemName: "tray.and.arrow.down").font(.system(size: 40)).foregroundStyle(.tint).accessibilityHidden(true)
            Text("This project has no data yet").font(.title2.bold())
            Text("Add your own EEM files, or drop them here. To try the app first, load the practice data: 32 simulated samples with blanks, absorbance and Raman scans.")
                .foregroundStyle(.secondary).multilineTextAlignment(.center).frame(maxWidth: 520)
            HStack {
                Button("Load Practice Data") { model.fillWithPracticeData() }.buttonStyle(.borderedProminent)
                Button("Add Files…") { model.pickFiles() }
                Button("Show Folder in Finder") { NSWorkspace.shared.open(URL(filePath: folder)) }
            }
            .controlSize(.large).padding(.top, 6).disabled(model.working != nil)
            Text("If you put files in the Samples, Blanks, Absorbance or Raman folder yourself, press Scan Folder afterwards.").font(.callout).foregroundStyle(.secondary)
        }
        .frame(maxWidth: .infinity).padding(.vertical, 30).card()
    }
}

struct FindingList: View {
    /// The most serious ones come first.
    let findings: [Finding]
    var body: some View {
        let order: [Status] = [.blocked, .warning, .good, .waiting]
        let sorted = order.flatMap { level in findings.filter { $0.level == level } }
        VStack(alignment: .leading, spacing: 0) {
            ForEach(Array(sorted.enumerated()), id: \.offset) { i, f in
                if i > 0 { Divider().padding(.leading, 44) }
                HStack(alignment: .firstTextBaseline, spacing: 12) {
                    StatusIcon(status: f.level).frame(width: 18)
                    VStack(alignment: .leading, spacing: 3) {
                        Text(f.what)
                        if !f.next.isEmpty { Text(f.next).font(.callout).foregroundStyle(.secondary) }
                    }
                    .textSelection(.enabled).fixedSize(horizontal: false, vertical: true).frame(maxWidth: 820, alignment: .leading)
                }
                .padding(.horizontal, 16).padding(.vertical, 11)
            }
        }
        .card(padding: 4)
    }
}

struct FileTable: View {
    @Environment(AppModel.self) private var model
    let files: [DataFile]
    var body: some View {
        Table(files) {
            TableColumn("Use") { f in
                Toggle("Use \(f.name)", isOn: Binding(get: { f.include }, set: { model.include(f, $0) })).labelsHidden()
            }.width(36)
            TableColumn("File", value: \.name).width(min: 120, ideal: 170)
            TableColumn("Type") { f in
                Picker("Type of \(f.name)", selection: Binding(get: { f.kind }, set: { model.kind(f, $0) })) { ForEach(FileKind.allCases, id: \.self) { Text($0.rawValue).tag($0) } }.labelsHidden()
            }.width(116)
            TableColumn("Day / batch") { cell($0, .batch, "Day or batch") }.width(min: 60, ideal: 80)
            TableColumn("Group") { cell($0, .group, "Group") }.width(min: 60, ideal: 80)
            TableColumn("Dilution") { cell($0, .dilution, "Dilution") }.width(min: 50, ideal: 60)
            TableColumn("DOC (mg/L)") { cell($0, .doc, "DOC") }.width(min: 60, ideal: 74)
            TableColumn("Certainty", value: \.confidence).width(70)
            TableColumn("Why", value: \.reason).width(min: 90, ideal: 150)
        }
        .frame(height: 380).disabled(model.working != nil)
    }
    private func cell(_ f: DataFile, _ field: AppModel.FileField, _ name: String) -> some View {
        TextField("\(name) of \(f.name)", text: Binding { model.value(f, field) } set: { model.set(f, field, $0) }, prompt: Text("")).labelsHidden()
            .foregroundStyle(model.problem(f, field) == nil ? AnyShapeStyle(.primary) : AnyShapeStyle(.red)).help(model.problem(f, field) ?? "")
    }
}

struct ModelTable: View {
    @Environment(AppModel.self) private var model
    let state: ProjectState
    var body: some View {
        Grid(alignment: .leading, horizontalSpacing: 16, verticalSpacing: 9) {
            GridRow { ForEach(["Components", "Explained %", "Gain %", "Core consistency %", "AB vs CD", "AC vs BD", "AD vs BC", "Splits passed", "Twin similarity", ""], id: \.self) { Text($0).frame(maxWidth: .infinity, alignment: .leading) } }
                .font(.callout.weight(.medium)).foregroundStyle(.secondary)
            ForEach(state.models) { m in
                Divider()
                GridRow {
                    HStack(spacing: 6) {
                        Text("\(m.components)").fontWeight(.semibold)
                        if m.components == state.recommended { Text("Suggested").font(.caption.weight(.medium)).foregroundStyle(.tint).padding(.horizontal, 7).padding(.vertical, 2).background(.tint.opacity(0.14), in: .capsule) }
                    }
                    Text(number(m.explained, 3)); Text(number(m.gain, 1))
                    Text((m.coreConsistency ?? -1) < 0 ? "below 0" : number(m.coreConsistency, 1)).foregroundStyle(verdict((m.coreConsistency ?? -1) >= limit("MinCoreConsistency")))
                    ForEach(0..<3, id: \.self) { i in
                        if i < m.splitTests.count { let t = m.splitTests[i]; Text("\(number(t.similarity, 3)) \(t.passed ? "✓" : "✕")").foregroundStyle(verdict(t.passed)) } else { Text("not possible").foregroundStyle(.secondary) }
                    }
                    if m.divisions > 1 { Text("\(m.divisionsPassed) of \(m.divisions)").foregroundStyle(verdict(5 * m.divisionsPassed >= 4 * m.divisions)) } else { Text("–").foregroundStyle(.secondary) }
                    Text(number(m.similarity, 2)).foregroundStyle(verdict((m.similarity ?? 1) < limit("MaxTwinSimilarity")))
                    if m.components == state.selected { Label("In use", systemImage: "checkmark").foregroundStyle(.tint).fontWeight(.medium) } else { Button("Use") { model.select(m.components) }.controlSize(.small).accessibilityLabel("Use \(m.components) components") }
                }
                .monospacedDigit()
            }
        }
        .disabled(model.working != nil)
        Text("Split-half (AB vs CD and so on) shows the lowest similarity of any component between two halves. \(state.settings["MatchThreshold"] ?? "0.95") or more passes. Splits passed counts the ways to divide the samples in which all three tests passed. Twin similarity is the highest similarity between two components of one model.").font(.callout).foregroundStyle(.secondary)
    }
    private func limit(_ name: String) -> Double { Double(state.settings[name] ?? "") ?? 0 }
    /// Green passes the rule, red does not.
    private func verdict(_ good: Bool) -> Color { good ? .green : .red }
}

/// A number with fixed digits, or nothing when it does not exist.
private func number(_ v: Double?, _ digits: Int) -> String { v.map { $0.formatted(.number.precision(.fractionLength(digits))) } ?? "" }
