import SwiftUI

/// A chart made by the engine. It is the same drawing as in the Windows app and the report, with the same lighter colours in dark mode.
struct ChartView: View {
    @Environment(AppModel.self) private var model
    let name: String
    var sample = 0
    @Environment(\.colorScheme) private var scheme
    @State private var image: NSImage?
    @State private var problem: String?
    @State private var width: Double = 0

    private struct Key: Hashable { let name: String; let sample, revision: Int; let width: Double; let dark: Bool }

    var body: some View {
        ZStack(alignment: .topLeading) {
            Color.clear.frame(maxWidth: .infinity).frame(height: 1)
                // Steps of 40, so that dragging the window edge does not redo the chart for every pixel.
                .onGeometryChange(for: Double.self) { max(200, min(1000, ($0.size.width / 40).rounded(.down) * 40)) } action: { width = $0 }
            if let image {
                Image(nsImage: image).resizable().aspectRatio(contentMode: .fit).frame(maxWidth: image.size.width)
                    .accessibilityLabel("Chart: \(name)")
            } else if let problem { Text(problem).foregroundStyle(.secondary) } else { ProgressView().frame(maxWidth: .infinity, minHeight: 200) }
        }
        .task(id: Key(name: name, sample: sample, revision: model.revision, width: width, dark: scheme == .dark)) {
            // While a calculation runs the engine is busy. Its end raises the revision, and the chart is drawn then.
            guard width > 0, model.working == nil || image == nil else { return }
            do {
                let chart = try await model.chart(name, sample: sample, width: width)
                guard !Task.isCancelled else { return }
                let picture = NSImage(data: Data((scheme == .dark ? Self.onDark(chart.svg) : chart.svg).utf8)); picture?.size = NSSize(width: chart.width, height: chart.height)
                image = picture; problem = picture == nil ? "The chart could not be drawn." : nil
            } catch { if !Task.isCancelled { image = nil; problem = error.localizedDescription } }
        }
    }

    /// The same table as in src/ParafacStudio.App/Theme.cs. White is the ring around a dot, which takes the colour of the card.
    private static let dark = ["#191919": "#f0f0f0", "#666666": "#ababab", "#e4e4e4": "#3d3f43", "#257de0": "#338ced", "#f47230": "#e76624", "#00b894": "#00a888",
                               "#f2a600": "#d28e05", "#ee7fac": "#e24d8b", "#008a17": "#0aac23", "#6a4ce2": "#9887ef", "#ec4647": "#eb6263", "#ffffff": "#25262b"]
    private static func onDark(_ svg: String) -> String { svg.replacing(/"(#[0-9a-fA-F]{6})"/) { "\"" + (dark[$0.1.lowercased()] ?? String($0.1)) + "\"" } }
}

/// A chart with a menu to choose the sample.
struct SampleChart: View {
    let name: String
    let samples: [String]
    @State private var sample: Int
    init(name: String, samples: [String], sample: Int = 0) { self.name = name; self.samples = samples; _sample = State(initialValue: sample) }
    var body: some View {
        if !samples.isEmpty {
            Picker("Sample", selection: $sample) { ForEach(samples.indices, id: \.self) { Text(samples[$0]).tag($0) } }.fixedSize()
            ChartView(name: name, sample: min(sample, samples.count - 1))
        }
    }
}
