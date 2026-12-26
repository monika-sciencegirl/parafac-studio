import Foundation

/// Talks to parafac-bridge, the C# engine that is packed inside the app. The protocol is described in src/ParafacStudio.Bridge/README.md.
@MainActor
final class Engine {
    enum Failure: LocalizedError {
        case missing, ended, message(String), stopped
        var errorDescription: String? {
            switch self {
            case .missing: "The analysis engine is missing from the app. Please install the app again."
            case .ended: "The analysis engine stopped unexpectedly. Please open the project again."
            case .message(let text): text
            case .stopped: "Stopped"
            }
        }
    }

    private struct Envelope: Decodable { let id: Int; let type: String; let text: String?; let message: String?; let state: ProjectState? }
    private struct Answer<T: Decodable>: Decodable { let result: T }
    private struct Waiting { let answer: CheckedContinuation<Data, Error>; let progress: ((String) -> Void)? }

    private var process: Process?
    private var input: FileHandle?
    private var waiting: [Int: Waiting] = [:]
    private var lastId = 0
    /// Counts the starts, so that late output of an old process is not taken for output of the new one.
    private var run = 0

    /// Called when an error or a stop also changed the project. Only for commands that report progress: a chart that fails changes nothing.
    var stateChanged: ((ProjectState) -> Void)?

    func ask<T: Decodable>(_ cmd: String, _ fields: [String: Any] = [:], as type: T.Type = T.self, progress: ((String) -> Void)? = nil) async throws -> T {
        if process == nil { try start() }
        lastId += 1; let id = lastId
        var request = fields; request["id"] = id; request["cmd"] = cmd
        var line = try JSONSerialization.data(withJSONObject: request); line.append(10)
        let data: Data = try await withCheckedThrowingContinuation { continuation in
            waiting[id] = Waiting(answer: continuation, progress: progress)
            do { try input?.write(contentsOf: line) } catch { waiting.removeValue(forKey: id)?.answer.resume(throwing: Failure.ended) }
        }
        return try JSONDecoder().decode(Answer<T>.self, from: data).result
    }

    /// Stops the calculation that is running. Its own request then ends with `Failure.stopped`.
    func stop() {
        guard process != nil else { return }
        lastId += 1
        if var line = try? JSONSerialization.data(withJSONObject: ["id": lastId, "cmd": "stop"]) { line.append(10); try? input?.write(contentsOf: line) }
    }

    private func start() throws {
        let program = Bundle.main.bundleURL.appending(path: "Contents/Helpers/parafac-bridge")
        guard FileManager.default.isExecutableFile(atPath: program.path) else { throw Failure.missing }
        let p = Process(), toEngine = Pipe(), fromEngine = Pipe()
        p.executableURL = program; p.standardInput = toEngine; p.standardOutput = fromEngine
        try p.run()
        run += 1; let current = run
        process = p; input = toEngine.fileHandleForWriting
        let output = fromEngine.fileHandleForReading
        // The engine ends by itself when the app quits, because its standard input is then closed.
        Thread.detachNewThread { [weak self] in
            var buffer = Data()
            while true {
                let part = output.availableData
                if part.isEmpty { break }
                buffer.append(part)
                guard let end = buffer.lastIndex(of: 10) else { continue }
                let lines = buffer[..<end].split(separator: 10).map { Data($0) }
                buffer = Data(buffer[(end + 1)...])
                DispatchQueue.main.async { MainActor.assumeIsolated { for line in lines { self?.receive(line, run: current) } } }
            }
            DispatchQueue.main.async { MainActor.assumeIsolated { self?.ended(run: current) } }
        }
    }

    private func receive(_ line: Data, run: Int) {
        guard run == self.run, let m = try? JSONDecoder().decode(Envelope.self, from: line) else { return }
        if m.type == "progress" { waiting[m.id]?.progress?(m.text ?? ""); return }
        guard let request = waiting.removeValue(forKey: m.id) else { return }
        if let state = m.state, request.progress != nil { stateChanged?(state) }
        switch m.type {
        case "result": request.answer.resume(returning: line)
        case "stopped": request.answer.resume(throwing: Failure.stopped)
        default: request.answer.resume(throwing: Failure.message(m.message ?? "Unknown problem"))
        }
    }

    private func ended(run: Int) {
        guard run == self.run else { return }
        process = nil; input = nil
        let all = waiting.values; waiting = [:]
        for w in all { w.answer.resume(throwing: Failure.ended) }
    }
}
