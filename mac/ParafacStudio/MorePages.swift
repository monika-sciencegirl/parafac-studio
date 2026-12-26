import SwiftUI

/// The title of a page, with its buttons on the right.
struct PageHead<Buttons: View>: View {
    @Environment(AppModel.self) private var model
    let title, summary, chapter: String
    @ViewBuilder let buttons: Buttons
    var body: some View {
        HStack(alignment: .top, spacing: 16) {
            VStack(alignment: .leading, spacing: 4) {
                Text(title).font(.largeTitle.bold()).accessibilityAddTraits(.isHeader)
                Text(summary).foregroundStyle(.secondary)
            }
            Spacer()
            HStack {
                HStack { buttons }.disabled(model.working != nil)
                HelpLink { model.showHelp(chapter) }.help("Help for this page")
            }
            .controlSize(.large).fixedSize()
        }
        .padding(.bottom, 4)
    }
}

// MARK: Optical indices

struct IndicesPage: View {
    @Environment(AppModel.self) private var model
    let state: ProjectState
    @State private var tables: IndexTables?
    @State private var problem: String?
    private var correct: StepState? { state.step(.correct) }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                PageHead(title: "Optical indices", summary: "Read from the corrected EEM and absorbance. They do not depend on the PARAFAC model.", chapter: "indices") {
                    Button("Save as Excel…") { model.saveIndices() }.disabled(correct?.done != true)
                    Button("Calculate") { model.run(.correct, stay: true) }.buttonStyle(.borderedProminent).disabled(!state.hasSamples)
                }
                SettingsCard("indices")
                if correct?.outdated == true { OutdatedNote() }
                if correct?.done != true {
                    ContentUnavailableView("Not calculated yet", systemImage: "tablecells", description: Text("Press Calculate. This runs the corrections first.")).frame(maxWidth: .infinity, minHeight: 260).card()
                    if let f = correct?.findings, !f.isEmpty { FindingList(findings: f) }
                } else if let tables {
                    Section(title: "Fluorescence", note: "Peaks in \(state.unit); an empty cell was not measured, or was too close to zero.") { NumberTable(data: tables.fluorescence) }
                    Section(title: "Absorption (UV-Vis)") { if let a = tables.absorption { NumberTable(data: a) } else { Text("There is no absorbance data in this project.").foregroundStyle(.secondary) } }
                    if !tables.remarks.rows.isEmpty { Section(title: "Remarks", note: "Read these before you use a value.") { TextTable(data: tables.remarks) } }
                    Section(title: "What they mean") { TextTable(data: tables.meaning) }
                } else if let problem { Text(problem).foregroundStyle(.secondary).card() } else { ProgressView().frame(maxWidth: .infinity, minHeight: 200) }
            }
            .padding(28).frame(maxWidth: 1120, alignment: .leading).frame(maxWidth: .infinity)
        }
        .background(Color.page)
        .task(id: model.revision) {
            guard correct?.done == true, model.working == nil || tables == nil else { return }
            do { tables = try await model.indices(); problem = nil } catch { problem = error.localizedDescription }
        }
    }
}

struct OutdatedNote: View {
    var body: some View { Label("The files or settings were changed after this step was run. Run it again.", systemImage: "exclamationmark.triangle.fill").foregroundStyle(.orange).card(padding: 14) }
}

// MARK: 3D and figures

struct FiguresPage: View {
    @Environment(AppModel.self) private var model
    let state: ProjectState
    @AppStorage("figure.source") private var sourceName = "Components"
    @State private var item = 0
    @State private var picture: CGImage?
    @State private var problem: String?
    /// The view while the picture is being turned, and where it began.
    @State private var turning: (rotation: Double, tilt: Double)?
    @State private var start: (rotation: Double, tilt: Double)?
    @State private var drawing = false
    @State private var again = false

    private var source: FigureSource? { state.figures.first { $0.name == sourceName } ?? state.figures.first }
    private var chosen: Int { min(item, max(0, (source?.items.count ?? 1) - 1)) }
    private var flat: Bool { model.value(.plot, "Kind") == "Map2D" }
    private struct Key: Hashable { let source: String; let item, plot: Int }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            PageHead(title: "3D and figures", summary: "Figures for your paper, at the size and resolution your journal asks for.", chapter: "figures") {
                if let source {
                    Button("Save All in This List…") { model.saveAllFigures(source) }
                    Button("Save This Figure…") { model.saveFigure(source, chosen) }.buttonStyle(.borderedProminent)
                }
            }
            if let source {
                HStack(alignment: .top, spacing: 18) {
                    VStack(alignment: .leading, spacing: 12) {
                        HStack {
                            Picker("Draw", selection: Binding { source.name } set: { sourceName = $0; item = 0 }) { ForEach(state.figures, id: \.name) { Text($0.name).tag($0.name) } }.labelsHidden().fixedSize()
                            Picker("Item", selection: Binding { chosen } set: { item = $0 }) { ForEach(source.items.indices, id: \.self) { Text(source.items[$0]).tag($0) } }.labelsHidden().fixedSize()
                            Spacer()
                        }
                        canvas
                        Text(flat ? "\(size). Saved at \(model.value(.plot, "Dpi")) dpi." : "Drag the picture to turn it. \(size), \(model.value(.plot, "Dpi")) dpi.").font(.callout).foregroundStyle(.secondary)
                    }
                    ScrollView {
                        VStack(alignment: .leading, spacing: 12) {
                            ForEach(model.options?.plot ?? [], id: \.title) { PlotGroup(group: $0) }
                            Button("Standard Look") { model.standardLook() }
                            Text("(auto) marks what the app takes from the data while a box is empty. Type a number to fix it, for example to give two figures the same scale. Clear the box to go back.\n\nIn titles, {name} and {unit} are filled in for you. Colours: #rrggbb, or a simple name such as red.\n\nBridge scatter gaps draws straight lines across the removed scatter bands. Say so in the caption if you use it. The analysis itself is not affected.")
                                .font(.callout).foregroundStyle(.secondary)
                        }
                        .padding(.trailing, 14).padding(.bottom, 28)
                    }
                    .frame(width: 330).disabled(model.working != nil)
                }
            } else {
                ContentUnavailableView {
                    Label("Nothing to draw yet", systemImage: "cube.transparent")
                } description: { Text("Check the data first, or run everything to see the components too.") } actions: {
                    Button("Run Everything") { model.runAll() }.buttonStyle(.borderedProminent)
                    Button("Check Data") { model.run(.check, stay: true) }
                }
                .controlSize(.large).disabled(!state.hasSamples || model.working != nil).frame(maxWidth: .infinity, minHeight: 300).card()
            }
        }
        .padding([.horizontal, .top], 28).frame(maxWidth: 1300, alignment: .leading).frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity, alignment: .top)
        .background(Color.page)
        .task(id: Key(source: source?.name ?? "", item: chosen, plot: model.plotRevision)) { draw() }
    }

    private var size: String { "\(model.value(.plot, "WidthCm")) x \(model.value(.plot, "HeightCm")) cm" }

    /// Always white, because it shows the figure as it will be printed.
    private var canvas: some View {
        ZStack {
            Color.white
            if let picture { Image(picture, scale: 2, label: Text("")).resizable().aspectRatio(contentMode: .fit).padding(12).accessibilityLabel("Figure of \(source?.items[chosen] ?? "")") }
            else if let problem { Text(problem).foregroundStyle(.black.opacity(0.6)).padding() } else { ProgressView() }
        }
        .aspectRatio(CGFloat(picture?.width ?? 12) / CGFloat(picture?.height ?? 10), contentMode: .fit)
        .clipShape(.rect(cornerRadius: 14)).overlay { RoundedRectangle(cornerRadius: 14).strokeBorder(.primary.opacity(0.1)) }
        .contentShape(.rect).pointerStyle(flat ? .default : turning == nil ? .grabIdle : .grabActive)
        .gesture(DragGesture(minimumDistance: 2).onChanged { g in
            let from = start ?? (Double(model.value(.plot, "Rotation")) ?? 215, Double(model.value(.plot, "Tilt")) ?? 30); start = from
            let r = (from.rotation - g.translation.width * 0.5).truncatingRemainder(dividingBy: 360)
            turning = (((r + 360).truncatingRemainder(dividingBy: 360)).rounded(), min(85, max(5, from.tilt + g.translation.height * 0.4)).rounded()); draw()
        }.onEnded { _ in
            guard let v = turning else { return }
            turning = nil; start = nil
            model.set(.plot, "Rotation", String(Int(v.rotation))); model.set(.plot, "Tilt", String(Int(v.tilt)))
        }, isEnabled: !flat && model.working == nil)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
    }

    /// Draws the newest wish. Wishes that arrive while the engine is drawing are put together into one.
    private func draw() {
        if drawing { again = true; return }
        drawing = true
        Task {
            repeat {
                again = false
                guard let source else { picture = nil; break }
                do {
                    let chart = try await model.figure(source.name, chosen, view: turning)
                    // About 1600 pixels wide, so that it is sharp in a wide window. The file has its own size.
                    let scale = (turning == nil ? 1600 : 900) / max(chart.width, chart.height)
                    picture = try await Task.detached { try FigureFile.bitmap(chart, scale: scale, clear: false) }.value; problem = nil
                    if let used = chart.automatic, used != model.automatic { model.automatic = used }
                } catch { picture = nil; problem = error.localizedDescription }
            } while again
            drawing = false
        }
    }
}

private struct PlotGroup: View {
    let group: OptionGroup
    @AppStorage private var open: Bool
    init(group: OptionGroup) { self.group = group; _open = AppStorage(wrappedValue: ["Type and view", "Size and resolution"].contains(group.title), "plot.\(group.title)") }
    var body: some View {
        DisclosureGroup(isExpanded: $open) {
            VStack(spacing: 9) { ForEach(group.items) { OptionField(target: .plot, option: $0) } }.padding(.top, 10).padding(.horizontal, 3)
        } label: { Text(group.title).font(.headline) }
        .card(padding: 14)
    }
}

// MARK: About

struct AboutPage: View {
    @Environment(AppModel.self) private var model
    @State private var about: AboutText?
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                HStack(spacing: 20) {
                    Image(.logo).resizable().frame(width: 96, height: 96).accessibilityHidden(true)
                    VStack(alignment: .leading, spacing: 4) {
                        Text("PARAFAC Studio").font(.largeTitle.bold()).accessibilityAddTraits(.isHeader)
                        Text("Version \(about?.version ?? "…"). PARAFAC analysis of fluorescence excitation-emission matrices.").foregroundStyle(.secondary)
                    }
                    Spacer()
                    if model.state == nil { Button("Back to Start", systemImage: "chevron.left") { model.page = .step(.files) }.controlSize(.large) }
                }
                Section(title: "Developed by") {
                    person("Dr. Monika", "www.drmonikamahajan.com"); person("Dr. Rahul Raoniar", "www.rahulraoniar.com")
                }
                Section(title: "Terms and conditions") { Text(about?.terms ?? "").textSelection(.enabled).frame(maxWidth: 820, alignment: .leading) }
            }
            .padding(28).frame(maxWidth: 1120, alignment: .leading).frame(maxWidth: .infinity)
        }
        .background(Color.page)
        .task { about = try? await model.about() }
    }
    private func person(_ name: String, _ site: String) -> some View { HStack(spacing: 14) { Text(name).frame(width: 150, alignment: .leading); if let url = URL(string: "https://" + site) { Link(site, destination: url) } } }
}
