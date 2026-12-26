import SwiftUI

@main
struct ParafacStudioApp: App {
    @State private var model = AppModel()
    @AppStorage("look") private var look = Look.system

    init() {
        signal(SIGPIPE, SIG_IGN)   // A write to an engine that has ended must give an error, not end the app.
        Self.leaveBoxesOnClickOutside()
    }

    /// macOS keeps a text box selected until another control takes over. Here a click anywhere outside is enough.
    private static func leaveBoxesOnClickOutside() {
        _ = NSEvent.addLocalMonitorForEvents(matching: .leftMouseDown) { event in
            // Open and save panels keep their own behaviour.
            if let window = event.window, !(window is NSPanel), let editor = window.firstResponder as? NSTextView, editor.isFieldEditor {
                let hit = window.contentView?.superview?.hitTest(event.locationInWindow)
                if !(hit is NSTextField || hit is NSTextView) { window.makeFirstResponder(nil) }
            }
            return event
        }
    }

    var body: some Scene {
        Window("PARAFAC Studio", id: "main") {
            ContentView().environment(model).frame(minWidth: 860, minHeight: 560)
                .onChange(of: look, initial: true) { NSApp.appearance = look.appearance }
                .task {
                    // Like the Windows app: a folder on the command line is opened at the start.
                    var folder: ObjCBool = false
                    if let path = CommandLine.arguments.dropFirst().first, FileManager.default.fileExists(atPath: path, isDirectory: &folder), folder.boolValue { model.open(URL(filePath: path)) }
                }
        }
        .defaultSize(width: 1180, height: 800)
        .commands {
            CommandGroup(replacing: .appInfo) { Button("About PARAFAC Studio") { model.page = .about } }
            CommandGroup(replacing: .newItem) {
                Button("Choose Data Folder…") { model.pickData() }.keyboardShortcut("o").disabled(model.working != nil)
                Menu("Open Recent") {
                    ForEach(model.recent, id: \.self) { folder in Button(URL(filePath: folder).lastPathComponent) { model.open(URL(filePath: folder)) } }
                    Divider()
                    Button("Clear Menu") { model.forgetAll() }
                }
                .disabled(model.recent.isEmpty || model.working != nil)
                Divider()
                Button("Add Files…") { model.pickFiles() }.disabled(model.state == nil || model.working != nil)
                Button("Try Demo Data") { model.tryDemo() }.disabled(model.working != nil)
            }
            CommandGroup(before: .toolbar) {
                Picker("Appearance", selection: $look) { ForEach(Look.allCases, id: \.self) { Text($0.rawValue).tag($0) } }
            }
            CommandGroup(replacing: .help) {
                Button("PARAFAC Studio Help") { model.showHelp() }.keyboardShortcut("?")
            }
            CommandMenu("Analysis") {
                Button("Run Everything") { model.runAll() }.keyboardShortcut("r").disabled(model.state?.hasSamples != true || model.working != nil)
                Button("Stop") { model.stop() }.keyboardShortcut(".").disabled(model.working == nil)
            }
        }
    }
}

enum Look: String, CaseIterable {
    case system = "Same as System", light = "Light", dark = "Dark"
    var appearance: NSAppearance? {
        switch self {
        case .system: nil
        case .light: NSAppearance(named: .aqua)
        case .dark: NSAppearance(named: .darkAqua)
        }
    }
}
