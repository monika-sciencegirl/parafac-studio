import SwiftUI

/// One setting: its name, and a box, switch or list to change it.
struct OptionField: View {
    @Environment(AppModel.self) private var model
    let target: AppModel.Target
    let option: Option

    private var text: Binding<String> { Binding { model.value(target, option.name) } set: { model.set(target, option.name, $0) } }
    private var isColor: Bool { target == .plot && (option.name == "Background" || (option.name.hasSuffix("Color") && option.type == .text)) }
    private var problem: String? { model.wrong["\(target).\(option.name)"] }

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Text(option.label).frame(maxWidth: .infinity, alignment: .leading).fixedSize(horizontal: false, vertical: true)
            switch option.type {
            case .switch: Toggle(option.label, isOn: Binding { text.wrappedValue == "True" } set: { text.wrappedValue = $0 ? "True" : "False" }).labelsHidden().toggleStyle(.switch).controlSize(.mini)
            case .choice: Picker(option.label, selection: text) { ForEach(option.choices, id: \.value) { Text($0.word).tag($0.value) } }.labelsHidden().fixedSize()
            case .number: box.frame(width: 74).multilineTextAlignment(.trailing)
            case .range: box.frame(width: 104).multilineTextAlignment(.trailing)
            case .text where option.name == "Font": Picker(option.label, selection: text) { ForEach(fonts, id: \.self) { Text($0).tag($0) } }.labelsHidden().fixedSize()
            case .text:
                if isColor { ColorPicker(option.label, selection: color, supportsOpacity: false).labelsHidden() }
                box.frame(width: isColor ? 80 : 150)
            }
        }
        .help(problem ?? (option.type == .range ? "Leave this empty and the app takes the value from the data. Type a number to fix it." : option.tip))
    }

    private var box: some View {
        TextField(option.label, text: text, prompt: Text(whenEmpty)).labelsHidden().textFieldStyle(.roundedBorder)
            .overlay { if problem != nil { RoundedRectangle(cornerRadius: 6).strokeBorder(.red, lineWidth: 1.5) } }
    }
    /// What an empty box means.
    private var whenEmpty: String {
        if option.type == .range { return model.automatic[option.name].map { $0 + " (auto)" } ?? "auto" }
        return option.type == .text && option.name.hasSuffix("Title") ? "No title" : ""
    }
    private var fonts: [String] { let all = ["Arial", "Helvetica", "Times New Roman", "Georgia", "Verdana", "Calibri", "Cambria"]; return all.contains(text.wrappedValue) ? all : [text.wrappedValue] + all }
    private var color: Binding<Color> {
        Binding { Color(hex: text.wrappedValue) ?? .white } set: { new in
            guard let c = NSColor(new).usingColorSpace(.sRGB) else { return }
            text.wrappedValue = String(format: "#%02x%02x%02x", Int((c.redComponent * 255).rounded()), Int((c.greenComponent * 255).rounded()), Int((c.blueComponent * 255).rounded()))
        }
    }
}

private extension Color {
    init?(hex: String) {
        guard hex.count == 7, hex.hasPrefix("#"), let v = Int(hex.dropFirst(), radix: 16) else { return nil }
        self.init(.sRGB, red: Double(v >> 16) / 255, green: Double(v >> 8 & 255) / 255, blue: Double(v & 255) / 255)
    }
}

/// The settings of one page in a card. With more than one group the card can be closed.
struct SettingsCard: View {
    @Environment(AppModel.self) private var model
    @AppStorage private var open: Bool
    private let page: String

    init(_ page: String) { self.page = page; _open = AppStorage(wrappedValue: true, "settings.\(page)") }

    var body: some View {
        let groups = model.options?.settings.filter { $0.page == page } ?? []
        if !groups.isEmpty {
            Group {
                if groups.count == 1 { fields(groups[0]) } else {
                    DisclosureGroup(isExpanded: $open) {
                        VStack(alignment: .leading, spacing: 18) {
                            ForEach(groups, id: \.title) { g in
                                VStack(alignment: .leading, spacing: 10) { Text(g.title).font(.subheadline.weight(.semibold)).foregroundStyle(.secondary); fields(g) }
                            }
                        }
                        .padding(.top, 14).padding(.horizontal, 3)
                    } label: {
                        Text("Settings").font(.headline).accessibilityAddTraits(.isHeader)
                    }
                }
            }
            .card().disabled(model.working != nil)
        }
    }
    private func fields(_ g: OptionGroup) -> some View {
        LazyVGrid(columns: [GridItem(.adaptive(minimum: 300), spacing: 36, alignment: .leading)], alignment: .leading, spacing: 10) {
            ForEach(g.items) { OptionField(target: .settings, option: $0) }
        }
    }
}

/// A table with many columns of numbers.
struct NumberTable: View {
    let data: TableData
    private struct Row: Identifiable { let id: Int; let cells: [String] }
    var body: some View {
        Table(data.rows.enumerated().map { Row(id: $0.offset, cells: $0.element) }) {
            TableColumnForEach(data.head.indices, id: \.self) { i in
                TableColumn(data.head[i]) { (r: Row) in Text(i < r.cells.count ? r.cells[i] : "").monospacedDigit() }.width(min: 56, ideal: i == 0 ? 110 : 84)
            }
        }
        .frame(height: min(CGFloat(data.rows.count) * 24 + 34, 400))
    }
}

/// A table with sentences, which take as many lines as they need.
struct TextTable: View {
    let data: TableData
    var body: some View {
        Grid(alignment: .topLeading, horizontalSpacing: 22, verticalSpacing: 9) {
            GridRow { ForEach(Array(data.head.enumerated()), id: \.offset) { Text($0.element) } }.font(.callout.weight(.medium)).foregroundStyle(.secondary)
            ForEach(Array(data.rows.enumerated()), id: \.offset) { _, row in
                Divider()
                GridRow { ForEach(Array(row.enumerated()), id: \.offset) { i, cell in Text(cell).fontWeight(i == 0 ? .medium : .regular).monospacedDigit().fixedSize(horizontal: false, vertical: true) } }
            }
        }
        .textSelection(.enabled)
    }
}
