import SwiftUI

struct HelpLine: Decodable { enum Kind: String, Decodable { case heading, point, step, text }; let kind: Kind; let label, text, head: String }
struct HelpTopic: Decodable, Identifiable { let key, title: String; let lines: [HelpLine]; var id: String { key } }
struct HelpAnswer: Decodable { let words: [String]; let topics: [HelpTopic] }

/// The guide. Its text comes from the engine, so it is the same as in the Windows app, apart from what works differently on the Mac.
struct HelpPage: View {
    @Environment(AppModel.self) private var model
    @State private var chapters: [HelpTopic] = []
    @State private var found: HelpAnswer?
    @State private var problem: String?
    @FocusState private var searching: Bool

    private var question: String { model.helpQuestion.trimmingCharacters(in: .whitespaces) }
    private var chapter: HelpTopic? { chapters.first { $0.key == model.helpChapter } ?? chapters.first }

    var body: some View {
        @Bindable var model = model
        VStack(alignment: .leading, spacing: 18) {
            HStack(alignment: .top, spacing: 16) {
                VStack(alignment: .leading, spacing: 4) {
                    Text("Help").font(.largeTitle.bold()).accessibilityAddTraits(.isHeader)
                    Text("How to go from raw files to a finished report.").foregroundStyle(.secondary)
                }
                Spacer()
                if model.state == nil { Button("Back to Start", systemImage: "chevron.left") { model.page = .step(.files) }.controlSize(.large) }
            }
            HStack(spacing: 8) {
                Image(systemName: "magnifyingglass").foregroundStyle(.secondary).accessibilityHidden(true)
                TextField("Search, for example: Raman, negative values, HIX", text: $model.helpQuestion).textFieldStyle(.plain).focused($searching)
                    .onExitCommand { model.helpQuestion = "" }
                if !model.helpQuestion.isEmpty { Button("Clear", systemImage: "xmark.circle.fill") { model.helpQuestion = ""; searching = true }.labelStyle(.iconOnly).buttonStyle(.plain).foregroundStyle(.secondary) }
            }
            .padding(.horizontal, 12).frame(height: 36).background(Color.card, in: .rect(cornerRadius: 10))
            .overlay { RoundedRectangle(cornerRadius: 10).strokeBorder(searching ? AnyShapeStyle(.tint) : AnyShapeStyle(.primary.opacity(0.12))) }
            .frame(maxWidth: 460)

            HStack(alignment: .top, spacing: 20) {
                ScrollView { chapterList }.frame(width: 230).scrollIndicators(.never)
                ScrollView {
                    VStack(alignment: .leading, spacing: 16) {
                        if let problem { Text(problem).foregroundStyle(.secondary).card() }
                        else if let found, !question.isEmpty { results(found) }
                        else if let chapter { Text(chapter.title).font(.title.bold()).accessibilityAddTraits(.isHeader); HelpLines(lines: chapter.lines, words: []).card(padding: 22) }
                        else { ProgressView().frame(maxWidth: .infinity, minHeight: 200) }
                    }
                    .frame(maxWidth: 780, alignment: .leading).padding(.bottom, 28).frame(maxWidth: .infinity, alignment: .leading)
                }
                .id(question.isEmpty ? model.helpChapter : "search")   // A new chapter starts at the top.
            }
        }
        .padding([.horizontal, .top], 28).frame(maxWidth: 1120, alignment: .leading).frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity, alignment: .top)
        .background(Color.page)
        .task {
            do { chapters = try await model.help("").topics } catch { problem = error.localizedDescription }
        }
        .task(id: question) {
            guard !question.isEmpty else { found = nil; return }
            // Wait until the reader stops typing.
            do { try await Task.sleep(for: .milliseconds(150)); let answer = try await model.help(question); if !Task.isCancelled { found = answer } } catch {}
        }
    }

    private var chapterList: some View {
        VStack(alignment: .leading, spacing: 2) {
            ForEach(chapters) { t in
                let hits = question.isEmpty ? 0 : found?.topics.first { $0.key == t.key }?.lines.count ?? 0
                let here = question.isEmpty && t.key == chapter?.key
                Button { open(t.key) } label: {
                    HStack(alignment: .firstTextBaseline) {
                        Text(t.title).multilineTextAlignment(.leading).fontWeight(here || hits > 0 ? .semibold : .regular)
                        Spacer(minLength: 4)
                        if hits > 0 { Text("\(hits)").font(.caption).monospacedDigit().foregroundStyle(.secondary) }
                    }
                    .padding(.horizontal, 10).padding(.vertical, 7).background(here ? AnyShapeStyle(.tint.opacity(0.15)) : AnyShapeStyle(.clear), in: .rect(cornerRadius: 8)).contentShape(.rect)
                }
                .buttonStyle(.plain).foregroundStyle(question.isEmpty || hits > 0 ? .primary : .secondary).accessibilityAddTraits(here ? .isSelected : [])
            }
        }
    }

    @ViewBuilder private func results(_ answer: HelpAnswer) -> some View {
        if answer.topics.isEmpty {
            ContentUnavailableView("Nothing found", systemImage: "magnifyingglass", description: Text("Try one shorter word, or choose a chapter on the left.")).frame(minHeight: 260).card()
        }
        ForEach(answer.topics) { t in
            VStack(alignment: .leading, spacing: 12) {
                Button { open(t.key) } label: { Label(t.title, systemImage: "chevron.right").labelStyle(TrailingIcon()).font(.headline) }.buttonStyle(.plain).foregroundStyle(.tint).help("Open this chapter")
                HelpLines(lines: t.lines, words: answer.words)
            }
            .card(padding: 20)
        }
    }

    private func open(_ key: String) { model.helpChapter = key; model.helpQuestion = "" }
}

private struct TrailingIcon: LabelStyle {
    func makeBody(configuration: Configuration) -> some View { HStack(spacing: 5) { configuration.title; configuration.icon.imageScale(.small) } }
}

struct HelpLines: View {
    let lines: [HelpLine]
    /// The words of a search. They are marked in the text.
    let words: [String]

    var body: some View {
        VStack(alignment: .leading, spacing: 9) {
            ForEach(Array(lines.enumerated()), id: \.offset) { i, l in
                switch l.kind {
                case .heading: Text(marked(l.text)).font(.headline).padding(.top, i == 0 ? 0 : 12).accessibilityAddTraits(.isHeader)
                case .text: Text(marked(l.text))
                case .step: row(Text(l.label).fontWeight(.semibold).monospacedDigit().foregroundStyle(.tint), Text(marked(l.text)))
                case .point: row(Text("•").foregroundStyle(.secondary), l.label.isEmpty ? Text(marked(l.text)) : Text("\(Text(marked(l.label + ":")).fontWeight(.semibold)) \(Text(marked(l.text)))"))
                }
            }
        }
        .lineSpacing(3).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
    }

    private func row(_ mark: some View, _ text: Text) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) { mark.frame(width: 20, alignment: .leading); text }
    }

    private func marked(_ s: String) -> AttributedString {
        var a = AttributedString(s)
        for w in words where !w.isEmpty {
            var from = a.startIndex
            while from < a.endIndex, let r = a[from...].range(of: w, options: .caseInsensitive) { a[r].backgroundColor = .yellow.opacity(0.35); from = r.upperBound }
        }
        return a
    }
}
