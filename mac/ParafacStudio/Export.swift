import AppKit
import PDFKit
import UniformTypeIdentifiers
import WebKit

struct ExportProblem: LocalizedError { let errorDescription: String?; init(_ text: String) { errorDescription = text } }

/// Turns a drawing of the engine into an image file at its true size in cm, like FigureExport.cs in the Windows app.
enum FigureFile: String, CaseIterable {
    case png, tif, jpg, svg
    var type: UTType { switch self { case .png: .png; case .tif: .tiff; case .jpg: .jpeg; case .svg: .svg } }
    var name: String { switch self { case .png: "PNG image"; case .tif: "TIFF image"; case .jpg: "JPG image"; case .svg: "SVG vector drawing" } }

    func data(_ chart: Chart, dpi: Int, transparent: Bool) throws -> Data {
        if self == .svg { return Data(chart.svg.utf8) }
        let dpi = min(max(dpi, 50), 2400)
        // Journals often refuse files with an alpha channel, so it is kept only when asked for.
        let image = try Self.bitmap(chart, scale: Double(dpi) / 96, clear: transparent && self != .jpg), out = NSMutableData()
        guard let file = CGImageDestinationCreateWithData(out, type.identifier as CFString, 1, nil) else { throw ExportProblem("The image could not be made.") }
        var about: [CFString: Any] = [kCGImagePropertyDPIWidth: dpi, kCGImagePropertyDPIHeight: dpi]
        if self == .tif { about[kCGImagePropertyTIFFDictionary] = [kCGImagePropertyTIFFCompression: 5] }   // LZW
        if self == .jpg { about[kCGImageDestinationLossyCompressionQuality] = 0.97 }
        CGImageDestinationAddImage(file, image, about as CFDictionary)
        guard CGImageDestinationFinalize(file) else { throw ExportProblem("The image could not be written.") }
        return out as Data
    }

    /// The drawing as pixels. A scale of 1 is 96 dpi.
    static func bitmap(_ chart: Chart, scale: Double, clear: Bool) throws -> CGImage {
        let w = (chart.width * scale).rounded(.up), h = (chart.height * scale).rounded(.up)
        guard w * h <= 250e6 else { throw ExportProblem("The image would be \(Int(w)) x \(Int(h)) pixels, which is too large. Lower the dpi or the size, or save as SVG.") }
        guard let picture = NSImage(data: Data(chart.svg.utf8)),
              let c = CGContext(data: nil, width: Int(w), height: Int(h), bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: (clear ? CGImageAlphaInfo.premultipliedLast : .noneSkipLast).rawValue)
        else { throw ExportProblem("The figure could not be drawn.") }
        if !clear { c.setFillColor(CGColor(srgbRed: 1, green: 1, blue: 1, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: w, height: h)) }
        c.interpolationQuality = .high; c.scaleBy(x: scale, y: scale)
        // The drawing hangs from the top edge, where the rounding up leaves no gap.
        let box = CGRect(x: 0, y: h / scale - chart.height, width: chart.width, height: chart.height)
        picture.size = box.size
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: false)
        picture.draw(in: box, from: .zero, operation: .sourceOver, fraction: 1)
        NSGraphicsContext.restoreGraphicsState()
        guard let image = c.makeImage() else { throw ExportProblem("The image could not be made.") }
        return image
    }
}

/// Prints report.html to a PDF with the web view of macOS. Nothing is sent anywhere.
/// The web view cannot mix upright and landscape pages, so the parts are printed one by one and joined.
@MainActor
final class ReportPdf: NSObject, WKNavigationDelegate {
    private static let long = 841.89, short = 595.28   // A4 in points
    private let web = WKWebView(frame: CGRect(x: 0, y: 0, width: 794, height: 1123))
    private let window: NSWindow
    private var loaded: CheckedContinuation<Void, Error>?
    private var printed: CheckedContinuation<Bool, Never>?

    override init() {
        // Never shown. A print operation needs a window around its view.
        window = NSWindow(contentRect: web.frame, styleMask: .borderless, backing: .buffered, defer: true)
        window.isReleasedWhenClosed = false
        super.init()
        window.contentView = web; web.navigationDelegate = self
        web.appearance = NSAppearance(named: .aqua)
    }

    func write(_ html: URL, to file: URL, progress: (String) -> Void) async throws {
        let work = FileManager.default.temporaryDirectory.appending(path: "ParafacStudio_" + UUID().uuidString)
        try FileManager.default.createDirectory(at: work, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: work) }
        try await withCheckedThrowingContinuation { loaded = $0; web.loadFileURL(html, allowingReadAccessTo: html.deletingLastPathComponent()) }

        // The margins are set below, so the page rules of the report are taken out. A heading goes along with the table that follows it.
        let parts = try await web.evaluateJavaScript("""
            for (const s of document.querySelectorAll('style')) s.textContent = s.textContent.replace(/@page[^{]*\\{([^{}]|\\{[^{}]*\\})*\\}/g, '').replace('.wide{page:wide}', '') + '.leave-out{display:none!important}';
            // A caption goes into the head of its table, and a heading stays with what follows, unless that is too long for one page.
            for (const cap of document.querySelectorAll('p.cap')) {
                const table = cap.nextElementSibling?.querySelector('table'), head = table?.tHead; if (!head) continue;
                const cell = document.createElement('td'); cell.colSpan = head.rows[0].cells.length; cell.className = 'cap'; cell.style.cssText = 'border:0;padding-bottom:6px;font-size:13px;white-space:normal'; cell.innerHTML = cap.innerHTML;
                head.insertRow(0).append(cell); cap.remove();
            }
            for (const box of document.querySelectorAll('body > div:not(.wide)')) if (box.offsetHeight < 700) box.style.breakInside = 'avoid';
            // The web view does not repeat the head of a table on the next page, so wide tables are cut into pieces of one page.
            for (const table of document.querySelectorAll('.wide table')) {
                const rows = [...table.tBodies].flatMap(b => [...b.rows]);
                table.style.breakInside = 'avoid';
                for (let i = 28, last = table; i < rows.length; i += 28) {
                    const more = document.createElement('table'); more.append(table.tHead.cloneNode(true)); more.createTBody().append(...rows.slice(i, i + 28));
                    more.style.breakInside = 'avoid'; more.style.marginTop = '14px'; last.after(more); last = more;
                }
            }
            for (const h of [...document.querySelectorAll('body > h2, body > h3')].reverse()) {
                const next = h.nextElementSibling; if (!next || next.classList.contains('wide') || next.offsetHeight > 700) continue;
                const box = document.createElement('div'); box.style.breakInside = 'avoid'; h.before(box); box.append(h, next);
            }
            window.parts = [];
            for (const e of document.body.children) {
                const wide = e.classList.contains('wide'), last = parts.at(-1);
                if (last && last.wide == wide) { last.items.push(e); continue; }
                const part = {wide, items: [e]};
                while (wide && last && /^H[23]$/.test(last.items.at(-1)?.tagName)) part.items.unshift(last.items.pop());
                if (last && !last.items.length) parts.pop();
                parts.push(part);
            }
            parts.map(p => p.wide)
            """) as? [Bool] ?? []
        guard !parts.isEmpty else { throw ExportProblem("The report is empty.") }

        let whole = PDFDocument()
        for (i, wide) in parts.enumerated() {
            try Task.checkCancellation(); progress("PDF: part \(i + 1) of \(parts.count)")
            _ = try await web.evaluateJavaScript("parts.forEach((p, i) => p.items.forEach(e => e.classList.toggle('leave-out', i != \(i)))); 0")
            let made = work.appending(path: "\(i).pdf"), info = NSPrintInfo()
            info.paperSize = wide ? NSSize(width: Self.long, height: Self.short) : NSSize(width: Self.short, height: Self.long)
            let edge = wide ? 34.0 : 42.5   // 12 and 15 mm
            info.leftMargin = edge; info.rightMargin = edge; info.topMargin = edge; info.bottomMargin = edge
            info.isHorizontallyCentered = false; info.isVerticallyCentered = false
            info.jobDisposition = .save; info.dictionary()[NSPrintInfo.AttributeKey.jobSavingURL] = made
            let job = web.printOperation(with: info)
            job.showsPrintPanel = false; job.showsProgressPanel = false; job.view?.frame = web.bounds
            let done = await withCheckedContinuation { printed = $0; job.runModal(for: window, delegate: self, didRun: #selector(didRun(_:success:info:)), contextInfo: nil) }
            guard done, let part = PDFDocument(url: made), part.pageCount > 0 else { throw ExportProblem("The PDF could not be made. Open the report in your browser instead, press Command-P and choose Save as PDF.") }
            for p in 0..<part.pageCount { if let page = part.page(at: p) { whole.insert(page, at: whole.pageCount) } }
        }
        try Self.numbered(whole).write(to: file, options: .atomic)
    }

    /// The same pages with a number at the bottom.
    private static func numbered(_ whole: PDFDocument) throws -> Data {
        let out = NSMutableData()
        guard let to = CGDataConsumer(data: out), let c = CGContext(consumer: to, mediaBox: nil, [kCGPDFContextTitle: "PARAFAC report", kCGPDFContextCreator: "PARAFAC Studio"] as CFDictionary) else { throw ExportProblem("The PDF could not be made.") }
        for i in 0..<whole.pageCount {
            guard let page = whole.page(at: i)?.pageRef else { continue }
            var box = page.getBoxRect(.mediaBox)
            c.beginPage(mediaBox: &box); c.drawPDFPage(page)
            let line = CTLineCreateWithAttributedString(NSAttributedString(string: "\(i + 1)", attributes: [.font: NSFont.systemFont(ofSize: 7.5), .foregroundColor: NSColor(white: 0.4, alpha: 1)]))
            c.textPosition = CGPoint(x: box.midX - CTLineGetTypographicBounds(line, nil, nil, nil) / 2, y: 20); CTLineDraw(line, c)
            c.endPage()
        }
        c.closePDF()
        return out as Data
    }

    @objc private func didRun(_ job: NSPrintOperation, success: Bool, info: UnsafeMutableRawPointer?) { printed?.resume(returning: success); printed = nil }
    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) { loaded?.resume(); loaded = nil }
    func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: Error) { loaded?.resume(throwing: error); loaded = nil }
    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) { loaded?.resume(throwing: error); loaded = nil }
}
