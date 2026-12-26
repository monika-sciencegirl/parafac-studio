import SwiftUI

extension Color {
    /// The page behind the cards, and the cards themselves.
    static let page = Color(nsColor: NSColor(name: nil) { $0.isDark ? NSColor(srgbRed: 0.098, green: 0.102, blue: 0.118, alpha: 1) : NSColor(srgbRed: 0.961, green: 0.965, blue: 0.976, alpha: 1) })
    static let card = Color(nsColor: NSColor(name: nil) { $0.isDark ? NSColor(srgbRed: 0.145, green: 0.149, blue: 0.169, alpha: 1) : .white })
}
private extension NSAppearance { var isDark: Bool { bestMatch(from: [.aqua, .darkAqua]) == .darkAqua } }

extension View {
    func card(padding: CGFloat = 18) -> some View {
        self.padding(padding).frame(maxWidth: .infinity, alignment: .leading)
            .background(Color.card, in: .rect(cornerRadius: 14))
            .overlay { RoundedRectangle(cornerRadius: 14).strokeBorder(.primary.opacity(0.08)) }
    }
}

/// A card with a title and, if needed, one line of explanation.
struct Section<Content: View>: View {
    let title: String
    var note: String?
    @ViewBuilder let content: Content
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 3) {
                Text(title).font(.headline).accessibilityAddTraits(.isHeader)
                if let note { Text(note).font(.callout).foregroundStyle(.secondary) }
            }
            content
        }
        .card()
    }
}

/// One important number.
struct Tile: View {
    let title: String
    let value: String
    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(value).font(.title.weight(.semibold)).monospacedDigit()
            Text(title).font(.callout).foregroundStyle(.secondary)
        }
        .card(padding: 16).accessibilityElement(children: .combine)
    }
}

extension StepID {
    var symbol: String {
        switch self {
        case .files: "folder"
        case .check: "checklist"
        case .correct: "slider.horizontal.3"
        case .model: "waveform.path.ecg"
        case .validate: "checkmark.shield"
        case .report: "doc.richtext"
        }
    }
    var summary: String {
        switch self {
        case .files: "The type of each file was detected. Change it in the table if it is wrong."
        case .check: "Looks for missing blanks, absorbance offsets, faulty wavelengths and other problems."
        case .correct: "Applies the corrections and shows the sample after each one."
        case .model: "Fits models with different numbers of components, tests them and suggests one."
        case .validate: "Checks how stable the model is, and which samples pull it or fit poorly."
        case .report: "Writes the charts, tables, methods text and references."
        }
    }
}
