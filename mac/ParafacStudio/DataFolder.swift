import Foundation

/// A quick look at a folder, before the engine reads the files in it.
nonisolated struct FolderLook: Sendable {
    /// Relative path and size of every data file. The results that the app wrote itself do not count.
    var files: Set<String> = []
    /// The folder holds so much that not everything was looked at.
    var huge = false
    var isProject = false
    var canWrite = true

    private static let endings: Set<String> = ["csv", "txt", "dat", "tsv", "xlsx"]
    private static let most = (files: 1000, items: 20000)

    @concurrent static func at(_ folder: URL) async -> FolderLook {
        let manager = FileManager.default, root = folder.resolvingSymlinksInPath().path + "/"
        var look = FolderLook(), items = 0
        look.isProject = manager.fileExists(atPath: folder.appending(path: "project.json").path)
        look.canWrite = manager.isWritableFile(atPath: folder.path)
        let keys: [URLResourceKey] = [.isRegularFileKey, .fileSizeKey]
        guard let all = manager.enumerator(at: folder, includingPropertiesForKeys: keys, options: .skipsHiddenFiles) else { return look }
        while let file = all.nextObject() as? URL {
            items += 1
            if items > most.items || look.files.count > most.files { look.huge = true; break }
            if ["results", "library"].contains(file.lastPathComponent.lowercased()) { all.skipDescendants(); continue }
            guard endings.contains(file.pathExtension.lowercased()), let about = try? file.resourceValues(forKeys: Set(keys)), about.isRegularFile == true else { continue }
            let path = file.resolvingSymlinksInPath().path
            look.files.insert("\(path.hasPrefix(root) ? String(path.dropFirst(root.count)) : path) \(about.fileSize ?? 0)")
        }
        return look
    }

    /// Folders that hold everything someone has, such as the desktop.
    static func isGeneral(_ folder: URL) -> Bool {
        let manager = FileManager.default, path = folder.standardizedFileURL.path
        let places = [FileManager.SearchPathDirectory.desktopDirectory, .documentDirectory, .downloadsDirectory].flatMap { manager.urls(for: $0, in: .userDomainMask) } + [manager.homeDirectoryForCurrentUser]
        return places.contains { $0.standardizedFileURL.path == path } || ["/", "/Users", "/Volumes", "/Applications"].contains(path)
    }

    /// True when practice data can go into the folder: it holds nothing but what the app itself puts into a new project.
    static func isEmpty(_ folder: URL) -> Bool {
        let own: Set<String> = ["project.json", "Samples", "Blanks", "Absorbance", "Raman", "Library", "Results"]
        return ((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []).allSatisfy { $0.hasPrefix(".") || own.contains($0) }
    }

    /// The folder for projects that the app makes by itself.
    private static let home = URL.documentsDirectory.appending(path: "PARAFAC Studio")

    /// Where the settings and results go when the app cannot save next to the data. A project that already uses the data is used again.
    static func project(for data: URL) -> (folder: URL, made: Bool) {
        let name = data.lastPathComponent, inside = data.path + "/"
        for n in 1... {
            let folder = home.appending(path: n == 1 ? name : "\(name) \(n)")
            if !FileManager.default.fileExists(atPath: folder.path) { return (folder, false) }
            guard let saved = try? Data(contentsOf: folder.appending(path: "project.json")), let project = try? JSONSerialization.jsonObject(with: saved) as? [String: Any] else { continue }
            if (project["Files"] as? [[String: Any]] ?? []).contains(where: { ($0["Path"] as? String)?.hasPrefix(inside) == true }) { return (folder, true) }
        }
        return (home, false)
    }

    /// Where the practice project goes. One that was made before is used again.
    static func practice() -> (folder: URL, made: Bool) {
        let manager = FileManager.default
        for n in 1... {
            let folder = home.appending(path: n == 1 ? "Practice project" : "Practice project \(n)")
            if !manager.fileExists(atPath: folder.path) || isEmpty(folder) {
                let samples = (try? manager.contentsOfDirectory(atPath: folder.appending(path: "Samples").path)) ?? []
                return (folder, samples.contains { !$0.hasPrefix(".") && $0 != "README.txt" })
            }
        }
        return (home, false)
    }
}

/// The projects that were opened last, newest first.
enum RecentProjects {
    private static let key = "recentProjects", most = 8
    static func load() -> [String] {
        (UserDefaults.standard.stringArray(forKey: key) ?? []).filter { FileManager.default.fileExists(atPath: $0 + "/project.json") }
    }
    static func add(_ folder: String) -> [String] { save([folder] + stored.filter { $0 != folder }) }
    static func remove(_ folder: String) -> [String] { save(stored.filter { $0 != folder }) }
    static func clear() -> [String] { save([]) }
    /// Also those that cannot be reached now, for example on a drive that is not connected.
    private static var stored: [String] { UserDefaults.standard.stringArray(forKey: key) ?? [] }
    private static func save(_ all: [String]) -> [String] { UserDefaults.standard.set(Array(all.prefix(most)), forKey: key); return load() }
}
