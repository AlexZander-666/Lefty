import AppKit
import CryptoKit

enum UpdateFailure: Error { case invalid, missingCLI, unavailable, exists, staleCatalog }

enum MacUpdateSource: Int, CaseIterable {
    case mirror, github

    func name(_ style: Appearance) -> String {
        switch self {
        case .mirror: return style.l("国内链接（镜像站）", "China mirror (GH-Proxy)")
        case .github: return style.l("国外链接（GitHub）", "International (GitHub)")
        }
    }

    func url(for package: MacUpdate?) throws -> URL {
        let address: String
        switch self {
        case .mirror:
            guard let package else { throw UpdateFailure.invalid }
            address = "https://gh-proxy.com/" + package.publicAddress
        case .github:
            if let package, package.origin == .catalog {
                address = package.publicAddress
            } else {
                address = try "https://api.github.com/" + ReleaseRequest.apiPath(for: package)
            }
        }
        guard let url = URL(string: address) else { throw UpdateFailure.invalid }
        return url
    }
}

struct MacUpdate {
    enum Origin { case github, catalog }
    let origin: Origin
    let sameVersion: Bool
    let tag: String
    let id: Int64?
    let name: String
    let size: Int64
    let digest: String
    fileprivate var publicAddress: String {
        "https://github.com/\(ReleaseRequest.repository)/releases/download/\(tag)/\(name)"
    }

    private struct Asset: Decodable {
        let id: Int64?
        let name: String
        let size: Int64
        let digest: String?
        let state: String?
    }

    private init(tag: String, asset: Asset, digest: String, origin: Origin, sameVersion: Bool) {
        self.origin = origin
        self.sameVersion = sameVersion
        self.tag = tag
        // A public catalog never chooses a GitHub API resource or an authenticated path.
        self.id = origin == .github ? asset.id : nil
        self.name = asset.name
        self.size = asset.size
        self.digest = digest
    }

    private struct Release: Decodable {
        let tag_name: String
        let draft: Bool?
        let prerelease: Bool?
        let published_at: String?
        let assets: [Asset]
    }

    private static func components(_ value: String) throws -> [Int] {
        let parts = value.split(separator: ".", omittingEmptySubsequences: false)
        guard (2...3).contains(parts.count) else { throw UpdateFailure.invalid }
        var numbers = try parts.map { part -> Int in
            guard let number = Int(part), number >= 0, String(number) == part else { throw UpdateFailure.invalid }
            return number
        }
        if numbers.count == 2 { numbers.append(0) }
        return numbers
    }

    static func available(in data: Data, current: String, origin: Origin = .github) throws -> MacUpdate? {
        // Windows and Mac are released independently. GitHub's "latest" can
        // point at a Windows-only tag even when a newer Mac build exists.
        let decoder = JSONDecoder()
        let releases: [Release]
        if let rows = try? decoder.decode([Release].self, from: data) {
            releases = rows
        } else if origin == .github, let one = try? decoder.decode(Release.self, from: data) {
            releases = [one]
        } else {
            throw UpdateFailure.invalid
        }
        let installed = try components(current)
        var best: (numbers: [Int], release: Release, name: String)?
        var ambiguous = false
        let dates = ISO8601DateFormatter()
        for release in releases {
            if origin == .github && (release.draft == nil || release.prerelease == nil) { throw UpdateFailure.invalid }
            guard release.draft != true, release.prerelease != true else { continue }
            let tag = release.tag_name
            let version = tag.hasPrefix("v") ? String(tag.dropFirst()) : tag
            let name = "Lefty-v\(version)-macos-universal.zip"
            guard let numbers = try? components(version), !numbers.lexicographicallyPrecedes(installed),
                  release.assets.contains(where: { $0.name == name }) else { continue }
            if let existing = best {
                if existing.numbers == numbers { ambiguous = true; continue }
                guard existing.numbers.lexicographicallyPrecedes(numbers) else { continue }
            }
            best = (numbers, release, name)
            ambiguous = false
        }
        guard let best else { return nil }
        if origin == .catalog {
            guard let date = best.release.published_at, dates.date(from: date) != nil else { throw UpdateFailure.invalid }
        }
        let matches = best.release.assets.filter { $0.name == best.name }
        guard !ambiguous, matches.count == 1, let asset = matches.first, asset.state == "uploaded",
              origin == .catalog || (asset.id ?? 0) > 0, asset.size > 0,
              asset.size <= 1_073_741_824, let digest = asset.digest, digest.hasPrefix("sha256:"),
              digest.utf8.count == 71, digest.dropFirst(7).allSatisfy({ $0.isASCII && $0.isHexDigit })
        else { throw UpdateFailure.invalid }
        return MacUpdate(tag: best.release.tag_name, asset: asset, digest: digest,
                         origin: origin, sameVersion: installed == best.numbers)
    }

    // Only publish a complete, verified ZIP. Stage on the same volume, outside Downloads.
    func save(in folder: URL, receive: (_ write: (Data) throws -> Void) throws -> Void) throws -> URL {
        let files = FileManager.default
        let stem = (name as NSString).deletingPathExtension
        guard let target = (0..<1000).lazy.map({ index in
            folder.appendingPathComponent(index == 0 ? self.name : "\(stem) (\(index)).zip")
        }).first(where: { !files.fileExists(atPath: $0.path) }) else { throw UpdateFailure.exists }
        let staging = try files.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: folder, create: true)
        defer { try? files.removeItem(at: staging) }
        let partial = staging.appendingPathComponent("update.part")
        try Data().write(to: partial, options: .withoutOverwriting)
        let output = try FileHandle(forWritingTo: partial)
        var count: Int64 = 0
        var hash = SHA256()
        do {
            try receive { chunk in
                try Task.checkCancellation()
                count += Int64(chunk.count)
                guard count <= size else { throw UpdateFailure.invalid }
                hash.update(data: chunk)
                try output.write(contentsOf: chunk)
            }
            let actual = hash.finalize().map { String(format: "%02x", $0) }.joined()
            guard count == size, digest.lowercased() == "sha256:" + actual else { throw UpdateFailure.invalid }
            try output.synchronize()
            try output.close()
        } catch {
            try? output.close()
            throw error
        }
        try Task.checkCancellation()
        try files.moveItem(at: partial, to: target)
        return target
    }
}

// Inspect redirect responses ourselves. The package URL never comes from release metadata.
final class UpdateRedirectPolicy: NSObject, URLSessionTaskDelegate {
    static func allows(_ url: URL, source: MacUpdateSource = .github) -> Bool {
        guard url.scheme == "https", url.user == nil, url.password == nil,
              url.port == nil || url.port == 443, let host = url.host?.lowercased() else { return false }
        guard source == .github else { return false }
        return ["release-assets.githubusercontent.com", "objects.githubusercontent.com",
                "github-releases.githubusercontent.com"].contains(host)
    }

    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

enum ReleaseRequest {
    static let repository = "AlexZander-666/Lefty"
    static let catalogAddress = "https://lefty.zuo.dpdns.org/downloads.json"
    enum Response { case checked(MacUpdate?), saved(URL) }

    static func apiPath(for package: MacUpdate?) throws -> String {
        let path = "repos/\(repository)/releases"
        guard let package else { return path + "?per_page=50" }
        guard package.origin == .github, let id = package.id, id > 0 else { throw UpdateFailure.invalid }
        return path + "/assets/\(id)"
    }

    static func mayUseCatalog(after error: Error, package: MacUpdate?) -> Bool {
        guard package == nil else { return false }
        switch error {
        case UpdateFailure.unavailable, UpdateFailure.missingCLI: return true
        case let network as URLError:
            return [.timedOut, .cannotFindHost, .cannotConnectToHost, .networkConnectionLost,
                    .dnsLookupFailed, .notConnectedToInternet, .resourceUnavailable].contains(network.code)
        default: return false
        }
    }

    static func run(_ process: Process, current: String, package: MacUpdate?, source: MacUpdateSource) async throws -> Response {
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieStorage = nil
        config.httpShouldSetCookies = false
        config.urlCredentialStorage = nil
        config.requestCachePolicy = .reloadIgnoringLocalCacheData
        config.timeoutIntervalForRequest = 30
        config.timeoutIntervalForResource = package == nil ? 30 : 900
        let session = URLSession(configuration: config)
        defer { session.invalidateAndCancel() }
        do {
            return try await request(session, process, current: current, package: package, source: source)
        } catch {
            guard source == .github, mayUseCatalog(after: error, package: package) else { throw error }
            try Task.checkCancellation()
            return try await catalog(session, current: current)
        }
    }

    private static func catalog(_ session: URLSession, current: String) async throws -> Response {
        guard let url = URL(string: catalogAddress) else { throw UpdateFailure.invalid }
        var request = URLRequest(url: url)
        request.setValue("Lefty", forHTTPHeaderField: "User-Agent")
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        request.setValue("no-cache", forHTTPHeaderField: "Cache-Control")
        let (file, response) = try await session.download(for: request, delegate: UpdateRedirectPolicy())
        defer { try? FileManager.default.removeItem(at: file) }
        try Task.checkCancellation()
        guard let http = response as? HTTPURLResponse, http.url == url, http.statusCode == 200,
              http.mimeType?.lowercased() == "application/json",
              let size = try file.resourceValues(forKeys: [.fileSizeKey]).fileSize, (1...1_048_576).contains(size)
        else { throw UpdateFailure.invalid }
        guard let package = try MacUpdate.available(in: Data(contentsOf: file), current: current, origin: .catalog)
        else { throw UpdateFailure.staleCatalog }
        return .checked(package)
    }

    private static func request(_ session: URLSession, _ process: Process, current: String,
                                package: MacUpdate?, source: MacUpdateSource) async throws -> Response {
        var url = try source.url(for: package)
        for hop in 0...3 {
            try Task.checkCancellation()
            var request = URLRequest(url: url)
            request.setValue("Lefty", forHTTPHeaderField: "User-Agent")
            request.setValue(package == nil ? "application/vnd.github+json" : "application/octet-stream",
                             forHTTPHeaderField: "Accept")
            let (file, response) = try await session.download(for: request, delegate: UpdateRedirectPolicy())
            defer { try? FileManager.default.removeItem(at: file) }
            try Task.checkCancellation()
            guard let http = response as? HTTPURLResponse else { throw UpdateFailure.unavailable }
            if source == .github && hop == 0 && package?.origin != .catalog && [401, 403, 404, 429].contains(http.statusCode) {
                return try signedIn(process, current: current, package: package)
            }
            if [301, 302, 303, 307, 308].contains(http.statusCode) {
                guard package != nil, let location = http.value(forHTTPHeaderField: "Location"),
                      let next = URL(string: location), UpdateRedirectPolicy.allows(next, source: source) else { throw UpdateFailure.invalid }
                url = next
                continue
            }
            guard http.statusCode == 200 else { throw UpdateFailure.unavailable }
            let size = try file.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? -1
            if let package {
                guard Int64(size) == package.size else { throw UpdateFailure.invalid }
                let folder = try FileManager.default.url(for: .downloadsDirectory, in: .userDomainMask,
                                                         appropriateFor: nil, create: true)
                let input = try FileHandle(forReadingFrom: file)
                defer { try? input.close() }
                return .saved(try package.save(in: folder) { write in
                    while let chunk = try input.read(upToCount: 65536), !chunk.isEmpty { try write(chunk) }
                })
            }
            guard size > 0 && size <= 4 * 1024 * 1024 else { throw UpdateFailure.invalid }
            return .checked(try MacUpdate.available(in: Data(contentsOf: file), current: current))
        }
        throw UpdateFailure.invalid
    }

    private static func signedIn(_ process: Process, current: String, package: MacUpdate?) throws -> Response {
        let candidates = ["/opt/homebrew/bin/gh", "/usr/local/bin/gh", "/opt/local/bin/gh"]
        guard let gh = candidates.first(where: { FileManager.default.isExecutableFile(atPath: $0) }) else {
            throw UpdateFailure.missingCLI
        }
        process.executableURL = URL(fileURLWithPath: gh)
        let endpoint = try apiPath(for: package)
        let accept = package == nil ? "application/vnd.github+json" : "application/octet-stream"
        process.arguments = ["api", "--hostname", "github.com", endpoint, "-H", "Accept: \(accept)"]
        var env = ProcessInfo.processInfo.environment
        env["GH_PROMPT_DISABLED"] = "1"
        env["GH_NO_UPDATE_NOTIFIER"] = "1"
        env["GH_DEBUG"] = nil
        env["GH_FORCE_TTY"] = nil
        process.environment = env
        process.standardInput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        let pipe = Pipe()
        process.standardOutput = pipe
        func stream(_ write: (Data) throws -> Void) throws {
            try Task.checkCancellation()
            try process.run()
            defer { if process.isRunning { process.terminate() } }
            let timeout = DispatchWorkItem { if process.isRunning { process.terminate() } }
            DispatchQueue.global().asyncAfter(deadline: .now() + (package == nil ? 30 : 900), execute: timeout)
            defer { timeout.cancel() }
            try Task.checkCancellation()
            while let chunk = try pipe.fileHandleForReading.read(upToCount: 64 * 1024), !chunk.isEmpty {
                try Task.checkCancellation()
                try write(chunk)
            }
            process.waitUntilExit()
            guard process.terminationStatus == 0 else { throw UpdateFailure.unavailable }
        }
        if let package {
            let folder = try FileManager.default.url(for: .downloadsDirectory, in: .userDomainMask,
                                                     appropriateFor: nil, create: true)
            return .saved(try package.save(in: folder, receive: stream))
        }
        var data = Data()
        try stream { chunk in
            guard data.count + chunk.count <= 4 * 1024 * 1024 else { throw UpdateFailure.invalid }
            data.append(chunk)
        }
        return .checked(try MacUpdate.available(in: data, current: current))
    }
}

@MainActor
final class UpdatePanel: NSWindowController, NSWindowDelegate {
    private static var active: UpdatePanel?
    static func present(_ style: Appearance, beside home: NSWindow) {
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        if active == nil {
            let current = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? ""
            active = UpdatePanel(style: style, current: current)
            active?.start()
        }
        active?.window?.placeBeside(home)
        active?.window?.makeKeyAndOrderFront(nil)
    }

    static func stop() { active?.close() }

    private let style: Appearance
    private let current: String
    private let status = NSTextField(wrappingLabelWithString: "")
    let sourcePicker = StudioSegments(frame: NSRect(x: 20, y: 62, width: 424, height: 36))
    private let actionButton = StudioButton(frame: .zero)
    private let dismissButton = StudioButton(frame: .zero)
    private var package: MacUpdate?
    private var saved: URL?
    private var process: Process?
    private var job: Task<ReleaseRequest.Response, Error>?

    init(style: Appearance, current: String) {
        self.style = style
        self.current = current
        let rect = NSRect(x: 0, y: 0, width: 464, height: 194)
        let panel = NSPanel(contentRect: rect, styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.title = LeftyCommand.updates.name(style)
        panel.delegate = self
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.level = .floating
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.backgroundColor = style.paper
        panel.center()
        let view = StudioPaper(frame: rect)
        panel.contentView = view
        let heading = NSTextField(labelWithString: style.l("左助", "Lefty") + " \(current)")
        heading.font = .systemFont(ofSize: 20, weight: .semibold)
        heading.frame = NSRect(x: 20, y: 146, width: 424, height: 28)
        status.frame = NSRect(x: 20, y: 64, width: 424, height: 74)
        for field in [heading, status] {
            field.textColor = style.ink
            field.autoresizingMask = [.minYMargin]
            view.addSubview(field)
        }
        sourcePicker.style = style
        sourcePicker.labelScale = 15.0 / 13
        sourcePicker.trackingMode = .selectOne
        sourcePicker.segmentCount = MacUpdateSource.allCases.count
        sourcePicker.segmentDistribution = .fillEqually
        sourcePicker.setAccessibilityLabel(style.l("更新下载来源", "Update download source"))
        for source in MacUpdateSource.allCases {
            sourcePicker.setLabel(source.name(style), forSegment: source.rawValue)
            sourcePicker.setToolTip(source.name(style), forSegment: source.rawValue)
        }
        sourcePicker.selectedSegment = MacUpdateSource.github.rawValue
        sourcePicker.isHidden = true
        view.addSubview(sourcePicker)
        func add(_ button: StudioButton, _ action: Selector, _ x: CGFloat, _ width: CGFloat) {
            button.frame = NSRect(x: x, y: 18, width: width, height: 32)
            button.style = style
            button.isBordered = false
            button.target = self
            button.action = action
            view.addSubview(button)
        }
        add(dismissButton, #selector(dismiss), 186, 92)
        dismissButton.keyEquivalent = "\u{1b}"
        add(actionButton, #selector(start), 288, 156)
        actionButton.primary = true
    }

    required init?(coder: NSCoder) { fatalError() }

    private func display(_ text: String, _ action: String, busy: Bool = false) {
        status.stringValue = text
        let hasChoice = package != nil && saved == nil
        if sourcePicker.isHidden == hasChoice {
            window?.setContentSize(NSSize(width: 464, height: hasChoice ? 242 : 194))
            sourcePicker.isHidden = !hasChoice
        }
        sourcePicker.isEnabled = hasChoice && !busy
        actionButton.setSymbol(busy ? "hourglass" : saved != nil ? "folder" : package != nil ? "arrow.down.to.line" : "arrow.clockwise", label: action)
        actionButton.isEnabled = !busy
        dismissButton.setSymbol("xmark", label: busy ? style.l("取消", "Cancel") : style.l("关闭", "Close"))
    }

    func offer(_ update: MacUpdate) {
        package = update
        let size = update.size < 100_000 ? "\(update.size) B" : String(format: "%.1f MB", Double(update.size) / 1_000_000)
        let origin = update.origin == .catalog ? style.l("官网目录可能滞后。", "The website catalog may lag behind. ") : ""
        let message = update.sameVersion ? style.l("可重新下载本机版本。", "Download your installed version again.") :
            style.l("发现比本机更新的版本。", "A newer version is available.")
        display(origin + message + style.l("校验后保存到「下载」。", " Saved in Downloads after verification.") +
                "\n\(update.name) · \(size)", style.l("下载并校验", "Download & Verify"))
    }

    @objc private func start() {
        guard job == nil else { return }
        if let saved { NSWorkspace.shared.activateFileViewerSelecting([saved]); return }
        let candidate = package
        guard let selected = MacUpdateSource(rawValue: sourcePicker.selectedSegment) else { return }
        let source: MacUpdateSource = candidate == nil ? .github : selected
        let version = current
        let request = Process()
        process = request
        display(candidate == nil ? style.l("正在检查 GitHub 正式版…", "Checking GitHub for stable releases…") :
                style.l("正在下载并校验更新包…", "Downloading and verifying the update…"), style.l("请稍候", "Working…"), busy: true)
        let task = Task.detached(priority: .utility) {
            try await ReleaseRequest.run(request, current: version, package: candidate, source: source)
        }
        job = task
        Task {
            let result = await task.result
            guard !task.isCancelled else { return }
            job = nil
            process = nil
            let retry = style.l("重试", "Retry")
            switch result {
            case .success(.checked(let update?)): offer(update)
            case .success(.checked(nil)):
                display(style.l("GitHub 没有本机或更高版本的 Mac 正式包。", "GitHub has no Mac package for this version or a newer one."),
                        style.l("再次检查", "Check Again"))
            case .failure(UpdateFailure.staleCatalog):
                display(style.l("GitHub 暂不可用。官网目录可能滞后，未找到本机或更高版本的 Mac 包。",
                                "GitHub is unavailable. The website catalog may lag behind and has no matching or newer Mac package."), retry)
            case .success(.saved(let file)):
                saved = file
                display(style.l("已通过 SHA-256 校验。退出换版前，请先另存重要草稿。",
                                "SHA-256 verified. Save your notes before quitting to upgrade.") + "\n" + file.lastPathComponent,
                        style.l("在访达中显示", "Show in Finder"))
            case .failure(UpdateFailure.exists):
                display(style.l("「下载」中已有同名文件。请先移走或重命名。", "A file with this name exists in Downloads. Move or rename it first."), retry)
            case .failure(UpdateFailure.missingCLI):
                display(style.l("无法匿名访问更新，且未找到 GitHub CLI。请稍后重试或检查私有仓库权限。",
                                "Anonymous access failed and GitHub CLI is unavailable. Retry later or check private repository access."), retry)
            case .failure(UpdateFailure.invalid):
                package = nil
                display(style.l("无法验证 Mac 更新包的来源、版本或 SHA-256，已停止下载。",
                                "Could not verify the package source, version or SHA-256. Download stopped."), retry)
            case .failure where source == .mirror:
                display(style.l("镜像下载失败。请检查网络和下载目录，或手动选择 GitHub。",
                                "Mirror download failed. Check the network and Downloads folder or select GitHub."), retry)
            case .failure:
                display(style.l("无法获取更新，请检查网络和下载目录。私有仓库需要已登录且有权限的 GitHub CLI。",
                                "Check the network and Downloads folder. Private releases require a signed-in GitHub CLI with access."), retry)
            }
        }
    }

    @objc private func dismiss() { close() }
    func windowWillClose(_ notification: Notification) {
        job?.cancel()
        if let process, process.isRunning { process.terminate() }
        Self.active = nil
    }
}
