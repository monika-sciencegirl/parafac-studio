import SwiftUI

struct ContentView: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        @Bindable var model = model
        Group {
            if let state = model.state {
                NavigationSplitView {
                    List(selection: $model.page) {
                        SwiftUI.Section("Analysis") {
                            ForEach(state.steps, id: \.id) { step in
                                HStack {
                                    Label(step.name, systemImage: step.id.symbol)
                                    Spacer()
                                    StatusIcon(status: step.outdated ? .warning : step.status).imageScale(.small)
                                }
                                .padding(.vertical, 4).tag(Page.step(step.id))
                            }
                        }
                        SwiftUI.Section("Results") {
                            Label("Optical indices", systemImage: "tablecells").padding(.vertical, 4).tag(Page.indices)
                            Label("3D and figures", systemImage: "cube.transparent").padding(.vertical, 4).tag(Page.figures)
                        }
                        SwiftUI.Section {
                            Label("Help", systemImage: "questionmark.circle").padding(.vertical, 4).tag(Page.help)
                            Label("About", systemImage: "info.circle").padding(.vertical, 4).tag(Page.about)
                        }
                    }
                    .safeAreaInset(edge: .top, spacing: 0) { Brand() }
                    .navigationSplitViewColumnWidth(min: 200, ideal: 225)
                } detail: {
                    switch model.page {
                    case .indices: IndicesPage(state: state)
                    case .figures: FiguresPage(state: state)
                    case .help: HelpPage()
                    case .about: AboutPage()
                    case .step(let id): if let step = state.step(id) { StepPage(state: state, step: step).id(id) }
                    case nil: ContentUnavailableView("Choose a step", systemImage: "sidebar.left")
                    }
                }
                .navigationTitle(URL(filePath: state.folder).lastPathComponent)
                .toolbar {
                    ToolbarItem(placement: .primaryAction) {
                        Button("Run Everything", systemImage: "play.fill") { model.runAll() }.labelStyle(.titleAndIcon).disabled(!state.hasSamples || model.working != nil)
                    }
                }
            } else if model.page == .help { HelpPage() } else if model.page == .about { AboutPage() } else { StartPage() }
        }
        .safeAreaInset(edge: .bottom, spacing: 0) { if model.state != nil || model.working != nil { StatusBar() } }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in model.refreshRecent(); model.noticeNewFiles() }
        .onChange(of: model.page) { model.noticeNewFiles() }
        .confirmationDialog("Use \u{201C}\(model.doubtful?.lastPathComponent ?? "")\u{201D} as the data folder?", isPresented: Binding(get: { model.doubtful != nil }, set: { if !$0 { model.doubtful = nil } }), presenting: model.doubtful) { folder in
            Button("Choose Another Folder\u{2026}") { model.pickData() }
            Button("Use This Folder") { model.open(folder, sure: true) }
            Button("Cancel", role: .cancel) {}
        } message: { _ in Text("It seems to hold much more than one set of measurements. The app reads every data file in the folder and its sub-folders, and saves its results there. It is better to choose a folder with only your EEM data.") }
        .alert("PARAFAC Studio", isPresented: Binding(get: { model.problem != nil }, set: { if !$0 { model.problem = nil } })) { Button("OK") {} } message: { Text(model.problem ?? "") }
    }
}

/// The logo and the name, above the steps.
struct Brand: View {
    var body: some View {
        HStack(spacing: 10) {
            Image(.logo).resizable().interpolation(.high).frame(width: 38, height: 38).accessibilityHidden(true)
            Text("PARAFAC Studio").font(.headline)
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 16).padding(.top, 6).padding(.bottom, 10).accessibilityElement(children: .combine)
    }
}

struct StartPage: View {
    @Environment(AppModel.self) private var model
    @State private var over = false
    var body: some View {
        GeometryReader { room in
            ScrollView { content.padding(40).frame(maxWidth: .infinity, minHeight: room.size.height) }.scrollBounceBehavior(.basedOnSize)
        }
        .background(Color.page)
        .overlay { if over { RoundedRectangle(cornerRadius: 14).strokeBorder(.tint, lineWidth: 3).padding(10).allowsHitTesting(false) } }
        .dropDestination(for: URL.self) { urls, _ in
            guard model.working == nil, let first = urls.first else { return false }
            guard first.hasDirectoryPath || (try? first.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) == true else { model.problem = "Please drop the folder that holds your data files, not single files."; return false }
            model.open(first); return true
        } isTargeted: { over = $0 }
    }

    private var content: some View {
        VStack(spacing: 28) {
            VStack(spacing: 10) {
                Image(.logo).resizable().frame(width: 112, height: 112).accessibilityHidden(true)
                Text("PARAFAC Studio").font(.system(size: 34, weight: .bold))
                Text("From raw fluorescence EEMs to a validated model and a full report.").font(.title3).foregroundStyle(.secondary)
            }
            HStack(alignment: .top, spacing: 16) {
                StartCard(title: "Choose Data Folder", text: "Pick the folder that holds your files, or drop it here. The app finds the samples, blanks and absorbance for you.", symbol: "folder", main: true) { model.pickData() }
                StartCard(title: "Try Demo Data", text: "New here? Try every step with 32 simulated samples. There is nothing to prepare.", symbol: "graduationcap", main: false) { model.tryDemo() }
            }
            .fixedSize(horizontal: false, vertical: true).frame(maxWidth: 600).disabled(model.working != nil)
            if !model.recent.isEmpty { RecentList(folders: Array(model.recent.prefix(5))).frame(maxWidth: 600).disabled(model.working != nil) }
            Text("Your raw files are never changed. The app saves its settings and results in the same folder.").font(.callout).foregroundStyle(.secondary)
            Button("How does it work? Read the guide", systemImage: "questionmark.circle") { model.showHelp("start") }.buttonStyle(.link)
        }
    }
}

struct RecentList: View {
    @Environment(AppModel.self) private var model
    let folders: [String]
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Recent projects").font(.headline)
            VStack(spacing: 0) {
                ForEach(Array(folders.enumerated()), id: \.element) { i, folder in
                    if i > 0 { Divider().padding(.leading, 44) }
                    Button { model.open(URL(filePath: folder)) } label: {
                        HStack(spacing: 12) {
                            Image(systemName: "folder").foregroundStyle(.tint).frame(width: 18).accessibilityHidden(true)
                            VStack(alignment: .leading, spacing: 1) {
                                Text(URL(filePath: folder).lastPathComponent)
                                Text((URL(filePath: folder).deletingLastPathComponent().path as NSString).abbreviatingWithTildeInPath).font(.callout).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
                            }
                            Spacer(minLength: 0)
                        }
                        .padding(.horizontal, 14).padding(.vertical, 8).contentShape(.rect)
                    }
                    .buttonStyle(.plain).help(folder)
                    .contextMenu {
                        Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([URL(filePath: folder)]) }
                        Button("Remove from This List") { model.forget(folder) }
                    }
                }
            }
            .background(Color.card, in: .rect(cornerRadius: 14))
            .overlay { RoundedRectangle(cornerRadius: 14).strokeBorder(.primary.opacity(0.08)) }
        }
    }
}

struct StartCard: View {
    let title, text, symbol: String
    let main: Bool
    let action: () -> Void
    @State private var over = false
    @Environment(\.isEnabled) private var enabled
    var body: some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 6) {
                Image(systemName: symbol).font(.title2.weight(.medium)).foregroundStyle(main ? AnyShapeStyle(.white) : AnyShapeStyle(.tint)).frame(height: 28).padding(.bottom, 8)
                Text(title).font(.headline).foregroundStyle(main ? .white : .primary)
                Text(text).font(.callout).foregroundStyle(main ? AnyShapeStyle(.white.opacity(0.88)) : AnyShapeStyle(.secondary)).multilineTextAlignment(.leading)
                Spacer(minLength: 0)
            }
            .padding(18).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .background(main ? AnyShapeStyle(.tint) : AnyShapeStyle(Color.card), in: .rect(cornerRadius: 14))
            .overlay { RoundedRectangle(cornerRadius: 14).strokeBorder(over && !main ? AnyShapeStyle(.tint) : AnyShapeStyle(.primary.opacity(0.08))) }
            .brightness(over && main ? 0.05 : 0).contentShape(.rect(cornerRadius: 14))
        }
        .buttonStyle(.plain).opacity(enabled ? 1 : 0.5).onHover { over = $0 && enabled }
    }
}

struct StatusBar: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        HStack(spacing: 10) {
            if let working = model.working {
                ProgressView().controlSize(.small)
                Text(working).lineLimit(1).contentTransition(.opacity)
                Spacer()
                Button("Stop") { model.stop() }.controlSize(.small)
            } else { Text(model.status).foregroundStyle(.secondary); Spacer() }
        }
        .font(.callout).padding(.horizontal, 16).frame(height: 34).background(.bar)
        .overlay(alignment: .top) { Divider() }
    }
}

struct StatusIcon: View {
    let status: Status
    var body: some View {
        switch status {
        case .good: Image(systemName: "checkmark.circle.fill").foregroundStyle(.green).accessibilityLabel("Good")
        case .warning: Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.orange).accessibilityLabel("Warning")
        case .blocked: Image(systemName: "xmark.octagon.fill").foregroundStyle(.red).accessibilityLabel("Blocked")
        case .waiting: Image(systemName: "circle").foregroundStyle(.tertiary).accessibilityLabel("Not run yet")
        }
    }
}
