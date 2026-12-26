import AppKit
import Observation
import UniformTypeIdentifiers

struct Finding: Decodable, Hashable { let level: Status; let what: String; let next: String }
enum Status: String, Decodable { case waiting = "Waiting", good = "Good", warning = "Warning", blocked = "Blocked" }
struct StepState: Decodable { let id: StepID; let name: String; let status: Status; let done: Bool; let outdated: Bool; let findings: [Finding] }
enum StepID: String, Decodable, CaseIterable { case files, check, correct, model, validate, report }
enum FileKind: String, Decodable, CaseIterable { case ignore = "Ignore", sample = "Sample", blank = "Blank", absorbance = "Absorbance", raman = "Raman" }
struct DataFile: Decodable, Identifiable { let key: String; let name: String; let kind: FileKind; let confidence: String; let reason: String; let include: Bool; let batch, group: String; let dilution, doc: Double; var id: String { key } }
struct AuditRow: Decodable, Hashable { let step: String; let method: String; let extent: String }
struct SplitTest: Decodable { let name: String; let similarity: Double?; let passed: Bool }
struct ModelRow: Decodable, Identifiable {
    let components: Int; let explained, gain, coreConsistency, similarity: Double?
    let splitsPassed, splits, divisions, divisionsPassed: Int; let splitTests: [SplitTest]; let exMax, emMax: [Double?]
    var id: Int { components }
}
struct ProjectState: Decodable {
    let folder: String; let notes: [String]; let steps: [StepState]; let files: [DataFile]; let samples: [String]; let audit: [AuditRow]
    let recommended: Int?; let selected: Int?; let unit: String; let models: [ModelRow]; let reportFolder: String?
    /// The PDF and the Word file, when they were made for this report.
    let saved: [String]
    /// The values of all settings and of the figure style, as text.
    let settings, plot: [String: String]
    let figures: [FigureSource]
    /// Results of the validation. `poorest` is the sample that fits worst.
    let outliers: [String]; let poorest: Int; let matches: [String]; let sensitivity: TableData?
    let errors, sampleErrors: TableData?; let errorNote: String
    var hasSamples: Bool { files.contains { $0.include && $0.kind == .sample } }
    func step(_ id: StepID) -> StepState? { steps.first { $0.id == id } }
}
struct Chart: Decodable {
    let width: Double; let height: Double; let svg: String
    /// Only for figures: what is used for the axis values that are left empty.
    var automatic: [String: String]?
}

struct FigureSource: Decodable, Hashable { let name: String; let items: [String] }
struct TableData: Decodable { let head: [String]; let rows: [[String]] }
struct IndexTables: Decodable { let fluorescence: TableData; let absorption: TableData?; let remarks, meaning: TableData }
struct AboutText: Decodable { let version, terms: String }

/// One box, switch or list.
struct Option: Decodable, Identifiable {
    enum Kind: String, Decodable { case `switch`, choice, text, number, range }
    struct Choice: Decodable, Hashable { let value, word: String }
    let name, label, tip: String; let type: Kind; let choices: [Choice]
    var id: String { name }
}
struct OptionGroup: Decodable { let page, title: String; let items: [Option] }
struct Options: Decodable { let settings, plot: [OptionGroup] }

enum Page: Hashable { case step(StepID), indices, figures, help, about }

@MainActor @Observable
final class AppModel {
    private(set) var state: ProjectState?
    /// Grows with every change of the project, so that charts know when to draw again.
    private(set) var revision = 0
    /// What is being done now, or nil when nothing runs.
    private(set) var working: String?
    private(set) var status = "Ready"
    var problem: String?
    var page: Page? = .step(.files)
    var helpChapter = "start"
    var helpQuestion = ""

    /// The boxes and lists for the settings and the figure style, as the engine describes them.
    private(set) var options: Options?

    @ObservationIgnored private let engine = Engine()
    @ObservationIgnored private var job: Task<Void, Never>?

    init() {
        engine.stateChanged = { [weak self] in self?.take($0) }
        Task { options = try? await engine.ask("describe") }
    }

    private func take(_ s: ProjectState) {
        state = s; revision += 1; plotRevision += 1
        if sending == 0 { drafts = [:]; wrong = [:] }
    }

    // MARK: Values that are typed or chosen

    /// What stands in a box now, also when it cannot be used. The engine gets every change at once, so nothing is lost when a button is pressed next.
    private var drafts: [String: String] = [:]
    /// Why a value cannot be used.
    private(set) var wrong: [String: String] = [:]
    /// Grows with every change of the figure style.
    private(set) var plotRevision = 0
    /// What the figure on screen uses for the axis values that are left empty.
    var automatic: [String: String] = [:]
    @ObservationIgnored private var sending = 0
    @ObservationIgnored private var lastSent: Task<Void, Never>?

    enum Target: String { case settings, plot }
    func value(_ target: Target, _ name: String) -> String { drafts["\(target).\(name)"] ?? (target == .plot ? state?.plot : state?.settings)?[name] ?? "" }
    func set(_ target: Target, _ name: String, _ text: String) {
        guard text != value(target, name) else { return }
        send("\(target).\(name)", text, "set", ["target": target.rawValue, "name": name, "value": text])
    }

    enum FileField: String { case batch, group, dilution, doc }
    private func stored(_ f: DataFile, _ field: FileField) -> String {
        switch field { case .batch: f.batch; case .group: f.group; case .dilution: f.dilution.formatted(Self.plain); case .doc: f.doc.formatted(Self.plain) }
    }
    private static let plain = FloatingPointFormatStyle<Double>(locale: Locale(identifier: "en_US_POSIX")).grouping(.never).precision(.fractionLength(0...10))
    func value(_ f: DataFile, _ field: FileField) -> String { drafts["\(f.key).\(field)"] ?? stored(f, field) }
    func problem(_ f: DataFile, _ field: FileField) -> String? { wrong["\(f.key).\(field)"] }
    func set(_ f: DataFile, _ field: FileField, _ text: String) {
        guard text != value(f, field) else { return }
        send("\(f.key).\(field)", text, "setFile", ["key": f.key, field.rawValue: text])
    }

    private func send(_ id: String, _ text: String, _ cmd: String, _ fields: [String: Any]) {
        drafts[id] = text; sending += 1
        lastSent = Task {
            do { state = try await engine.ask(cmd, fields); wrong[id] = nil; if id.hasPrefix("plot.") { plotRevision += 1 } }
            catch { wrong[id] = error.localizedDescription }
            sending -= 1
        }
    }

    // MARK: Work

    /// Does one longer job. The window stays alive, and only one job runs at a time.
    private func work(_ what: String, checked: Bool = false, _ action: @escaping () async throws -> Void, then: (() -> Void)? = nil) {
        guard working == nil else { return }
        working = what
        job = Task {
            do {
                await lastSent?.value
                if checked, let text = wrong.values.first { throw ExportProblem(text) }
                try await action()
                status = "Ready"; then?()
            } catch Engine.Failure.stopped { status = "Stopped" }
            catch is CancellationError { status = "Stopped" }
            catch Engine.Failure.ended { state = nil; status = "Stopped by a problem"; problem = Engine.Failure.ended.localizedDescription }
            catch { status = "Stopped by a problem"; problem = error.localizedDescription }
            working = nil
        }
    }

    /// Sends one command that changes the project.
    private func perform(_ what: String, _ cmd: String, _ fields: [String: Any] = [:], checked: Bool = false, then: (() -> Void)? = nil) {
        work(what, checked: checked, { self.take(try await self.engine.ask(cmd, fields, progress: { self.working = $0 })) }, then: then)
    }

    // MARK: The data folder

    /// A folder that is probably not meant, such as the whole desktop. The window asks before it is used.
    var doubtful: URL?
    private(set) var recent = RecentProjects.load()
    /// The data files that were in the folder when it was last read.
    @ObservationIgnored private var seen: FolderLook?

    /// Uses a folder with data, or an empty one, or a project that was made before.
    func open(_ folder: URL, sure: Bool = false) {
        work("Opening the folder", {
            let look = await FolderLook.at(folder)
            if !sure, !look.isProject, look.huge || FolderLook.isGeneral(folder) { self.doubtful = folder; return }
            guard look.canWrite else { try await self.openElsewhere(folder, look); return }
            self.take(try await self.engine.ask("open", ["folder": folder.path], progress: { self.working = $0 }))
            self.opened(look)
        })
    }
    /// For data that the app may read but not change, such as a locked folder or a CD: the project goes into Documents, and the files stay where they are.
    private func openElsewhere(_ data: URL, _ look: FolderLook) async throws {
        guard !look.files.isEmpty else { throw ExportProblem("\u{201C}\(data.lastPathComponent)\u{201D} holds no data files, and the app cannot save anything in it. Please choose another folder.") }
        let place = FolderLook.project(for: data)
        try FileManager.default.createDirectory(at: place.folder, withIntermediateDirectories: true)
        take(try await engine.ask("open", ["folder": place.folder.path], progress: { self.working = $0 }))
        if !place.made { working = "Reading files"; take(try await engine.ask("add", ["paths": [data.path]], progress: { self.working = $0 })) }
        opened(await FolderLook.at(place.folder))
        if !place.made { problem = "\u{201C}\(data.lastPathComponent)\u{201D} is a read-only folder on your Mac, so the app can\u{2019}t save in it. Your files are fine. Settings and results are saved in Documents \u{203A} PARAFAC Studio \u{203A} \(place.folder.lastPathComponent)." }
    }
    private func practice(_ folder: URL) {
        work("Making the demo data", {
            self.take(try await self.engine.ask("demo", ["folder": folder.path], progress: { self.working = $0 }))
            self.opened(await FolderLook.at(folder))
        })
    }
    private func opened(_ look: FolderLook) {
        seen = look; page = .step(.files)
        if let state { recent = RecentProjects.add(state.folder) }
    }
    /// The app chooses the folder. Demo data that were made before are opened again.
    func tryDemo() { let p = FolderLook.practice(); if p.made { open(p.folder) } else { practice(p.folder) } }
    /// Puts the demo data into the open project when its folder is empty, and into a folder of their own otherwise.
    func fillWithDemo() { if let state, FolderLook.isEmpty(URL(filePath: state.folder)) { practice(URL(filePath: state.folder)) } else { tryDemo() } }

    func refreshRecent() { recent = RecentProjects.load() }
    func forget(_ folder: String) { recent = RecentProjects.remove(folder) }
    func forgetAll() { recent = RecentProjects.clear() }

    /// Reads the folder again when files were put into it or taken out. Otherwise nothing happens, so that finished results stay.
    func noticeNewFiles() {
        guard page == .step(.files), working == nil, let folder = state?.folder else { return }
        Task {
            let now = await FolderLook.at(URL(filePath: folder))
            guard page == .step(.files), working == nil, state?.folder == folder, !now.huge, let seen, !seen.huge, now.files != seen.files else { return }
            rescan()
        }
    }

    /// Without a kind, the type of each file is detected.
    func add(_ paths: [URL], as kind: FileKind? = nil) {
        var fields: [String: Any] = ["paths": paths.map(\.path)]; if let kind { fields["kind"] = kind.rawValue }
        perform("Reading files", "add", fields) { self.page = .step(.files) }
    }
    func pickFiles(as kind: FileKind? = nil) {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true; panel.canChooseFiles = true; panel.allowsMultipleSelection = true
        panel.message = kind.map { "Choose files or folders. All of them are added as \($0.rawValue)." } ?? "Choose data files or folders. They stay where they are."; panel.prompt = "Add"
        if panel.runModal() == .OK { add(panel.urls, as: kind) }
    }
    func rescan() {
        guard let folder = state?.folder else { return }
        work("Scanning the folder", {
            let look = await FolderLook.at(URL(filePath: folder))
            self.take(try await self.engine.ask("rescan", progress: { self.working = $0 })); self.seen = look
        })
    }
    func include(_ file: DataFile, _ on: Bool) { perform("Saving", "setFile", ["key": file.key, "include": on]) }
    func kind(_ file: DataFile, _ kind: FileKind) { perform("Saving", "setFile", ["key": file.key, "kind": kind.rawValue]) }
    func select(_ components: Int) { perform("Choosing the model", "select", ["components": components]) }
    func stop() { job?.cancel(); engine.stop() }

    func run(_ step: StepID, stay: Bool = false) { perform("Working", "run", ["step": step.rawValue], checked: true) { if !stay { self.go(to: step) } } }
    func runAll() { runAll(first: nil) }
    private func runAll(first: (() async throws -> Void)?) {
        work("Working", checked: true, {
            try await first?()
            self.take(try await self.engine.ask("run", ["step": "all"], progress: { self.working = $0 }))
        }) {
            // Go to the last step that was reached: the report, or the step that blocked the rest.
            self.go(to: self.state?.steps.last { $0.status != .waiting }?.id ?? .files)
        }
    }
    func leaveOutAndRunAgain() { runAll { self.take(try await self.engine.ask("leaveOut", progress: { _ in })) } }

    // MARK: Figures and files

    /// With a view the picture is only a quick one, for turning it with the mouse.
    func figure(_ source: String, _ item: Int, view: (rotation: Double, tilt: Double)? = nil) async throws -> Chart {
        var fields: [String: Any] = ["source": source, "item": item]
        if let view { fields["rotation"] = view.rotation; fields["tilt"] = view.tilt }
        return try await engine.ask("figure", fields)
    }
    func standardLook() { perform("Saving", "standardLook") }
    private var dpi: Int { Int(state?.plot["Dpi"] ?? "") ?? 600 }
    private var transparent: Bool { state?.plot["Transparent"] == "True" }

    func saveFigure(_ source: FigureSource, _ item: Int) {
        let panel = NSSavePanel(), kinds = NSPopUpButton()
        kinds.addItems(withTitles: FigureFile.allCases.map(\.name))
        let choice = SaveKinds(panel, kinds)
        panel.nameFieldStringValue = Self.safe(source.items[item]); panel.accessoryView = choice.row; panel.isExtensionHidden = false; choice.changed()
        guard panel.runModal() == .OK, let file = panel.url else { return }
        let kind = choice.kind
        work("Saving the figure", checked: true, {
            let chart = try await self.figure(source.name, item)
            try await Self.save(chart, kind, file, dpi: self.dpi, transparent: self.transparent)
        }) { self.status = "Saved \(file.path)" }
    }
    /// TIFF and SVG, as in the Windows app. Files that already exist are left alone.
    func saveAllFigures(_ source: FigureSource) {
        guard let folder = Self.pickFolder("Choose a folder for the figures") else { return }
        var done = 0
        work("Saving the figures", checked: true, {
            for (i, name) in source.items.enumerated() {
                try Task.checkCancellation(); self.working = "Saving figure \(i + 1) of \(source.items.count)"
                let files = [FigureFile.tif, .svg].map { ($0, folder.appending(path: Self.safe(name) + "." + $0.rawValue)) }.filter { !FileManager.default.fileExists(atPath: $0.1.path) }
                guard !files.isEmpty else { continue }
                let chart = try await self.figure(source.name, i)
                for (kind, file) in files { try await Self.save(chart, kind, file, dpi: self.dpi, transparent: self.transparent); done += 1 }
            }
        }) { self.status = "Saved \(done) files (TIFF and SVG) in \(folder.path). Files that already existed were left alone." }
    }
    private nonisolated static func save(_ chart: Chart, _ kind: FigureFile, _ file: URL, dpi: Int, transparent: Bool) async throws {
        try await Task.detached { try kind.data(chart, dpi: dpi, transparent: transparent).write(to: file, options: .atomic) }.value
    }
    private static func safe(_ name: String) -> String { name.map { "/:\\".contains($0) ? "_" : String($0) }.joined() }

    func indices() async throws -> IndexTables { try await engine.ask("indices") }
    func saveIndices() {
        let panel = NSSavePanel(); panel.nameFieldStringValue = "optical_indices.xlsx"; panel.allowedContentTypes = [UTType(filenameExtension: "xlsx") ?? .data]
        if panel.runModal() == .OK, let file = panel.url { perform("Saving the table", "saveIndices", ["file": file.path]) { self.status = "Saved \(file.path)" } }
    }

    func savePdf() {
        guard let folder = state?.reportFolder.map({ URL(filePath: $0) }) else { return }
        let file = folder.appending(path: "report.pdf")
        work("Making the PDF", {
            try await ReportPdf().write(folder.appending(path: "report.html"), to: file) { self.working = $0 }
            self.take(try await self.engine.ask("state"))
        }) { self.status = "Saved \(file.path)"; NSWorkspace.shared.open(file) }
    }
    func saveWord() {
        guard let folder = state?.reportFolder.map({ URL(filePath: $0) }) else { return }
        let file = folder.appending(path: "report.docx")
        work("Making the Word file", {
            // The engine writes the Word file, and gets the charts as PNG images from here.
            let images = FileManager.default.temporaryDirectory.appending(path: "ParafacStudio_" + UUID().uuidString)
            try FileManager.default.createDirectory(at: images, withIntermediateDirectories: true)
            defer { try? FileManager.default.removeItem(at: images) }
            let charts: [Chart] = try await self.engine.ask("reportFigures")
            for (i, chart) in charts.enumerated() {
                try Task.checkCancellation(); self.working = "Word report: figure \(i + 1) of \(charts.count)"
                try await Self.save(chart, .png, images.appending(path: "\(i).png"), dpi: 220, transparent: false)
            }
            self.take(try await self.engine.ask("word", ["images": images.path], progress: { self.working = $0 }))
        }) { self.status = "Saved \(file.path)"; NSWorkspace.shared.open(file) }
    }
    func about() async throws -> AboutText { try await engine.ask("about") }

    /// Shows the result of a calculation, unless the help is being read in the meantime.
    private func go(to step: StepID) { if page != .help && page != .about { page = .step(step) } }

    /// Opens the help. The chapters of the steps have the same names as the steps.
    func showHelp(_ chapter: String? = nil) { if let chapter { helpChapter = chapter }; helpQuestion = ""; page = .help }
    func help(_ question: String) async throws -> HelpAnswer { try await engine.ask("help", ["question": question]) }

    func chart(_ name: String, sample: Int, width: Double) async throws -> Chart { try await engine.ask("chart", ["name": name, "sample": sample, "width": width]) }

    static func pickFolder(_ message: String) -> URL? {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true; panel.canChooseFiles = false; panel.canCreateDirectories = true
        panel.message = message; panel.prompt = "Choose"
        return panel.runModal() == .OK ? panel.url : nil
    }
    func pickData() { if let f = Self.pickFolder("Choose the folder that holds your data, or a project you made before. Your raw files are never changed.") { open(f) } }
}

/// The list of file types in the save panel. It keeps the ending of the name in step.
@MainActor
private final class SaveKinds: NSObject {
    let row = NSStackView(); private let panel: NSSavePanel, menu: NSPopUpButton
    var kind: FigureFile { FigureFile.allCases[max(0, menu.indexOfSelectedItem)] }
    init(_ panel: NSSavePanel, _ menu: NSPopUpButton) {
        self.panel = panel; self.menu = menu
        super.init()
        row.setViews([NSTextField(labelWithString: "Format:"), menu], in: .center); row.edgeInsets = NSEdgeInsets(top: 10, left: 10, bottom: 10, right: 10)
        menu.target = self; menu.action = #selector(changed)
    }
    @objc func changed() { panel.allowedContentTypes = [kind.type] }
}
