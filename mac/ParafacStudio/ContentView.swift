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
    var body: some View {
        VStack(spacing: 32) {
            VStack(spacing: 10) {
                Image(.logo).resizable().frame(width: 112, height: 112).accessibilityHidden(true)
                Text("PARAFAC Studio").font(.system(size: 34, weight: .bold))
                Text("From raw fluorescence EEMs to a validated model and a full report.").font(.title3).foregroundStyle(.secondary)
            }
            HStack(alignment: .top, spacing: 16) {
                StartCard(title: "New project", text: "Start an empty project for your own data.", symbol: "plus", main: true) { model.pickNew() }
                StartCard(title: "Open project", text: "Go on with a project folder you already have.", symbol: "folder", main: false) { model.pickOpen() }
                StartCard(title: "Practice project", text: "New here? Try every step with ready-made demo data.", symbol: "graduationcap", main: false) { model.pickPractice() }
            }
            .fixedSize(horizontal: false, vertical: true).frame(maxWidth: 740).disabled(model.working != nil)
            Text("A project is one folder that holds your data and the results. Your raw files are never changed.").font(.callout).foregroundStyle(.secondary)
            Button("How does it work? Read the guide", systemImage: "questionmark.circle") { model.showHelp("start") }.buttonStyle(.link)
        }
        .padding(40).frame(maxWidth: .infinity, maxHeight: .infinity).background(Color.page)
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
