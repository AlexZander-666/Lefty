import AppKit
import CryptoKit

private enum UpdateFailure: Error { case invalid, missingCLI, unavailable, exists }

struct MacUpdate: Decodable {
    let id: Int64
    let name: String
    let size: Int64
    let digest: String?

    private struct Release: Decodable {
        let tag_name: String
        let draft: Bool
        let prerelease: Bool
        let assets: [MacUpdate]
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

    static func available(in data: Data, current: String) throws -> MacUpdate? {
        let release = try JSONDecoder().decode(Release.self, from: data)
        guard !release.draft, !release.prerelease else { throw UpdateFailure.invalid }
        let tag = release.tag_name
        let version = tag.hasPrefix("v") ? String(tag.dropFirst()) : tag
        guard try components(current).lexicographicallyPrecedes(components(version)) else { return nil }
        let matches = release.assets.filter { $0.name == "ZBW-v\(version)-macos-universal.zip" }
        guard matches.count == 1, let asset = matches.first, asset.id > 0, asset.size > 0,
              asset.size <= 1_073_741_824, let digest = asset.digest, digest.hasPrefix("sha256:"),
              digest.utf8.count == 71, digest.dropFirst(7).allSatisfy(\.isHexDigit)
        else { throw UpdateFailure.invalid }
        return asset
    }

    // Only publish a complete, verified ZIP. Stage on the same volume, outside Downloads.
    func save(in folder: URL, receive: (_ write: (Data) throws -> Void) throws -> Void) throws -> URL {
        let files = FileManager.default
        let target = folder.appendingPathComponent(name)
        guard !files.fileExists(atPath: target.path) else { throw UpdateFailure.exists }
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
            guard count == size, digest?.lowercased() == "sha256:" + actual else { throw UpdateFailure.invalid }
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

// Use gh's existing github.com session. The app never asks for a token or follows URLs from the release.
private enum ReleaseRequest {
    static let repository = "AlexZander-666/Zephyr"
    enum Response { case checked(MacUpdate?), saved(URL) }

    static func run(_ process: Process, current: String, package: MacUpdate?) throws -> Response {
        let candidates = ["/opt/homebrew/bin/gh", "/usr/local/bin/gh", "/opt/local/bin/gh"]
        guard let gh = candidates.first(where: { FileManager.default.isExecutableFile(atPath: $0) }) else {
            throw UpdateFailure.missingCLI
        }
        process.executableURL = URL(fileURLWithPath: gh)
        let endpoint = package.map { "assets/\($0.id)" } ?? "latest"
        let accept = package == nil ? "application/vnd.github+json" : "application/octet-stream"
        process.arguments = ["api", "--hostname", "github.com", "repos/\(repository)/releases/\(endpoint)", "-H", "Accept: \(accept)"]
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
    static func present(_ style: Appearance) {
        if #available(macOS 14, *) { NSApp.activate() }
        else { NSApp.activate(ignoringOtherApps: true) }
        if active == nil {
            let current = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? ""
            active = UpdatePanel(style: style, current: current)
            active?.start()
        }
        active?.window?.makeKeyAndOrderFront(nil)
    }

    static func stop() { active?.close() }

    private let style: Appearance
    private let current: String
    private let status = NSTextField(wrappingLabelWithString: "")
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
        panel.title = style.l("检查更新", "Check for Updates")
        panel.delegate = self
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.level = .floating
        panel.appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        panel.backgroundColor = style.paper
        panel.center()
        let view = StudioPaper(frame: rect)
        panel.contentView = view
        let heading = NSTextField(labelWithString: style.l("纸波纹", "Zephyr") + " \(current)")
        heading.font = .systemFont(ofSize: 20, weight: .semibold)
        heading.frame = NSRect(x: 20, y: 146, width: 424, height: 28)
        status.frame = NSRect(x: 20, y: 64, width: 424, height: 74)
        for field in [heading, status] {
            field.textColor = style.ink
            view.addSubview(field)
        }
        func add(_ button: StudioButton, _ action: Selector, _ x: CGFloat, _ width: CGFloat) {
            button.frame = NSRect(x: x, y: 18, width: width, height: 32)
            button.style = style
            button.isBordered = false
            button.target = self
            button.action = action
            view.addSubview(button)
        }
        let web = StudioButton(frame: .zero)
        web.title = style.l("GitHub 发布页", "GitHub Releases")
        add(web, #selector(openReleases), 20, 142)
        add(dismissButton, #selector(dismiss), 186, 92)
        dismissButton.keyEquivalent = "\u{1b}"
        add(actionButton, #selector(start), 288, 156)
        actionButton.primary = true
    }

    required init?(coder: NSCoder) { fatalError() }

    private func display(_ text: String, _ action: String, busy: Bool = false) {
        status.stringValue = text
        actionButton.title = action
        actionButton.isEnabled = !busy
        dismissButton.title = busy ? style.l("取消", "Cancel") : style.l("关闭", "Close")
    }

    func offer(_ update: MacUpdate) {
        package = update
        let size = update.size < 100_000 ? "\(update.size) B" : String(format: "%.1f MB", Double(update.size) / 1_000_000)
        display(style.l("发现新版本。下载并校验后保存在「下载」文件夹，不会自动安装。",
                        "Update available. The verified ZIP will be saved in Downloads. Installation is manual.") +
                "\n\(update.name) · \(size)", style.l("下载并校验", "Download & Verify"))
    }

    @objc private func start() {
        guard job == nil else { return }
        if let saved { NSWorkspace.shared.activateFileViewerSelecting([saved]); return }
        let candidate = package
        let version = current
        let request = Process()
        process = request
        display(candidate == nil ? style.l("正在检查 GitHub 正式版…", "Checking GitHub for stable releases…") :
                style.l("正在下载并校验更新包…", "Downloading and verifying the update…"), style.l("请稍候", "Working…"), busy: true)
        let task = Task.detached(priority: .utility) {
            try ReleaseRequest.run(request, current: version, package: candidate)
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
                display(style.l("GitHub 上没有更新的正式版。", "No newer stable release is available on GitHub."),
                        style.l("再次检查", "Check Again"))
            case .success(.saved(let file)):
                saved = file
                display(style.l("已通过 SHA-256 校验。退出换版前，请先另存重要草稿。",
                                "SHA-256 verified. Save your notes before quitting to upgrade.") + "\n" + file.lastPathComponent,
                        style.l("在访达中显示", "Show in Finder"))
            case .failure(UpdateFailure.exists):
                display(style.l("「下载」中已有同名文件。请先移走或重命名。", "A file with this name exists in Downloads. Move or rename it first."), retry)
            case .failure(UpdateFailure.missingCLI):
                display(style.l("未找到 GitHub CLI。可点「GitHub 发布页」，使用有权访问仓库的账号在浏览器中下载。",
                                "GitHub CLI was not found. Choose GitHub Releases to download in your browser with an account that has access."), retry)
            case .failure(UpdateFailure.invalid):
                package = nil
                display(style.l("未找到可验证的 Mac 更新包。请查看 GitHub 发布页。",
                                "No verifiable Mac update was found. Check GitHub Releases."), retry)
            case .failure:
                display(style.l("无法检查或下载。请检查网络、下载目录及 GitHub CLI 登录状态，或在浏览器中打开发布页。需要私有仓库访问权限。",
                                "Check your network, Downloads folder and GitHub CLI sign-in, or open GitHub Releases in your browser. Private repository access is required."), retry)
            }
        }
    }

    @objc private func openReleases() {
        if let url = URL(string: "https://github.com/\(ReleaseRequest.repository)/releases/latest") {
            NSWorkspace.shared.open(url)
        }
    }
    @objc private func dismiss() { close() }
    func windowWillClose(_ notification: Notification) {
        job?.cancel()
        if let process, process.isRunning { process.terminate() }
        Self.active = nil
    }
}
