import AppKit
import Darwin
import QuartzCore

enum LinkDownload {
    enum Quality: Int, CaseIterable, Codable {
        case best = 0, p2160 = 2160, p1440 = 1440, p1080 = 1080, p720 = 720, p480 = 480

        var filter: String { self == .best ? "" : "[height<=\(rawValue)]" }
        func name(_ style: Appearance) -> String {
            self == .best ? style.l("最高", "Best available") : "\(rawValue)p"
        }
    }

    struct Settings: Codable, Equatable {
        private static let key = "Luobi.linkDownload.v1"
        var quality = Quality.best
        var folder: String?

        static func decode(_ data: Data?) -> Self {
            guard let data, let value = try? JSONDecoder().decode(Self.self, from: data) else { return Self() }
            if let path = value.folder, !path.hasPrefix("/") || path.contains("\0") { return Self() }
            return value
        }

        static func load() -> Self { decode(UserDefaults.standard.data(forKey: key)) }

        func save() {
            if let data = try? JSONEncoder().encode(self) { UserDefaults.standard.set(data, forKey: Self.key) }
        }

        func destination() throws -> URL {
            if let folder {
                var directory: ObjCBool = false
                guard FileManager.default.fileExists(atPath: folder, isDirectory: &directory), directory.boolValue else {
                    throw CocoaError(.fileNoSuchFile)
                }
                return URL(fileURLWithPath: folder, isDirectory: true)
            }
            return try FileManager.default.url(for: .downloadsDirectory, in: .userDomainMask,
                                               appropriateFor: nil, create: true)
        }
    }

    enum Kind: Int, CaseIterable {
        case video, audio, subtitles, all

        func name(_ style: Appearance) -> String {
            switch self {
            case .video: return style.l("视频", "Video")
            case .audio: return style.l("音频 · MP3", "Audio · MP3")
            case .subtitles: return style.l("字幕", "Subtitles")
            case .all: return style.l("全部", "All")
            }
        }

        var symbol: String {
            switch self {
            case .video: return "film"
            case .audio: return "waveform"
            case .subtitles: return "captions.bubble"
            case .all: return "square.stack.3d.up"
            }
        }

        func unavailable(_ style: Appearance) -> String {
            switch self {
            case .video: return style.l("未找到可下载的视频。", "No video available.")
            case .audio: return style.l("未找到可下载的音频。", "No audio available.")
            case .subtitles: return style.l("未找到中英文字幕。", "No Chinese or English subtitles found.")
            case .all: return style.l("未找到完整音视频。", "No video with audio available.")
            }
        }

        func arguments(_ link: String, quality: Quality = .best) -> [String] {
            var result = ["--ignore-config", "--no-plugin-dirs", "--no-remote-components", "--no-geo-bypass",
                          "--no-cookies", "--no-cookies-from-browser", "--no-cache-dir",
                          "--no-playlist", "--playlist-items", "1", "--match-filters", "!playlist_index & !is_live",
                          "--no-overwrites", "--socket-timeout", "20", "--retries", "2", "--no-progress",
                          "--output", "%(title).100B.%(ext)s"]
            let cap = quality.filter
            let video = "bv*\(cap)+ba/b\(cap)"
            switch self {
            case .video: result += ["--format", video + "/bv\(cap)"]
            case .audio: result += ["--format", "ba/b", "--extract-audio", "--audio-format", "mp3"]
            case .subtitles: result += ["--skip-download", "--write-auto-subs"]
            case .all: result += ["--format", video, "--keep-video", "--extract-audio", "--audio-format", "mp3"]
            }
            if self == .subtitles || self == .all {
                result += ["--write-subs", "--sub-langs",
                           "(?i)(?:en(?:[-_](?:us|gb|orig))?|zh(?:[-_](?:hans|hant|cn|tw|hk|sg|orig))*|cmn(?:[-_](?:hans|hant))?|chs|cht|zho|chi|ai-(?:zh|en))",
                           "--sub-format", "srt/vtt/best"]
            }
            return result + ["--", link]
        }

        func allows(_ ext: String) -> Bool {
            switch self {
            case .video: return ["mp4", "mkv", "webm", "mov", "flv", "m4v", "avi", "ts", "mpeg", "3gp", "ogv"].contains(ext)
            case .audio: return ext == "mp3"
            case .subtitles: return ["vtt", "srt", "ass", "ssa", "ttml", "json3", "srv1", "srv2", "srv3"].contains(ext)
            case .all: return Kind.video.allows(ext) || Kind.audio.allows(ext) || Kind.subtitles.allows(ext)
            }
        }
    }

    // Screen literal hosts, including abbreviated IPv4 forms. DNS and redirects are resolved by yt-dlp.
    static func accepts(_ link: String) -> Bool {
        guard link.utf16.count <= 8192, !link.contains("\\"),
              link.rangeOfCharacter(from: .whitespacesAndNewlines.union(.controlCharacters)) == nil,
              let parts = URLComponents(string: link), ["http", "https"].contains(parts.scheme?.lowercased() ?? ""),
              parts.user == nil, parts.password == nil, let host = parts.host?.lowercased(),
              !host.isEmpty, !host.hasSuffix("."), !host.hasSuffix(".local"), !host.hasSuffix(".localhost"),
              let rawHost = parts.percentEncodedHost, !rawHost.contains("%"),
              (1...65535).contains(parts.port ?? 443), parts.url != nil else { return false }
        if host.contains(":") {
            var address = in6_addr()
            let literal = host.trimmingCharacters(in: CharacterSet(charactersIn: "[]"))
            return inet_pton(AF_INET6, literal, &address) == 1 && withUnsafeBytes(of: address) { ($0[0] & 0xe0) == 0x20 }
        }
        var address = in_addr()
        if inet_aton(host, &address) == 1 {
            let ip = UInt32(bigEndian: address.s_addr)
            let a = ip >> 24, b = (ip >> 16) & 255
            return a > 0 && a < 224 && a != 10 && a != 127 &&
                !(a == 172 && (16...31).contains(b)) && !(a == 192 && b == 168) &&
                !(a == 169 && b == 254) && !(a == 100 && (64...127).contains(b))
        }
        return host.contains(".") && host.split(separator: ".").last?.first?.isLetter == true
    }

    static func binary(_ name: String) -> String? {
        ["/opt/homebrew/bin/", "/usr/local/bin/"].map { $0 + name }.first { FileManager.default.isExecutableFile(atPath: $0) }
    }

    enum Failure {
        case unavailable, restricted, refused, unsupported

        // Keep only a short overlap to recognize messages split across reads. Never display or log raw output.
        static func read(_ stream: FileHandle) -> Failure? {
            var failure: Failure?
            var tail = ""
            while let bytes = try? stream.read(upToCount: 4096), !bytes.isEmpty {
                let text = tail + String(decoding: bytes, as: UTF8.self).lowercased()
                if text.contains("login required") || text.contains("sign in to confirm") ||
                    text.contains("only available when logged in") || text.contains("fresh cookies") {
                    failure = .restricted
                } else if failure == nil {
                    if text.contains("requested format is not available") || text.contains("no video formats found") ||
                        text.contains("no audio stream") || text.contains("unable to obtain file audio codec") {
                        failure = .unavailable
                    } else if text.contains("unsupported url") {
                        failure = .unsupported
                    } else if text.contains("http error 403") || text.contains("http error 412") || text.contains("http error 429") {
                        failure = .refused
                    }
                }
                tail = String(text.suffix(64))
            }
            return failure
        }

        func message(_ kind: Kind, _ style: Appearance) -> String {
            switch self {
            case .unavailable: return kind.unavailable(style)
            case .restricted: return style.l("平台要求登录或验证，请使用官方下载。", "Login required. Use the site’s download option.")
            case .refused: return style.l("平台拒绝请求，请稍后重试。", "The site refused the request. Try again later.")
            case .unsupported: return style.l("暂不支持这个链接。", "Unsupported link.")
            }
        }
    }

    static func save(_ kind: Kind, from stage: URL, to folder: URL) throws -> [URL] {
        let files = FileManager.default
        let keys: Set<URLResourceKey> = [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey]
        let entries = try files.contentsOfDirectory(at: stage, includingPropertiesForKeys: Array(keys), options: .skipsHiddenFiles)
        var candidates = try entries.filter { url in
            guard kind.allows(url.pathExtension.lowercased()) else { return false }
            let data = try url.resourceValues(forKeys: keys)
            return data.isRegularFile == true && data.isSymbolicLink != true && (data.fileSize ?? 0) > 0
        }
        if kind == .all {
            // --keep-video retains the input streams too. Only the merged file shares the MP3 stem.
            let audio = candidates.filter { Kind.audio.allows($0.pathExtension.lowercased()) }
            guard audio.count == 1, let track = audio.first,
                  let movie = candidates.first(where: {
                      Kind.video.allows($0.pathExtension.lowercased()) &&
                          $0.deletingPathExtension() == track.deletingPathExtension()
                  }) else { return [] }
            candidates = [movie, track] + candidates.filter { Kind.subtitles.allows($0.pathExtension.lowercased()) }
        }
        var saved: [URL] = []
        for url in candidates {
            let name = url.deletingPathExtension().lastPathComponent
            var target = folder.appendingPathComponent(url.lastPathComponent)
            var number = 2
            while files.fileExists(atPath: target.path) {
                target = folder.appendingPathComponent("\(name) (\(number)).\(url.pathExtension)")
                number += 1
            }
            try files.moveItem(at: url, to: target)
            saved.append(target)
            if kind == .video || kind == .audio { break }
        }
        return saved
    }
}

@MainActor
final class DownloadDots: NSView {
    private let dots = (0..<6).map { _ in CALayer() }

    init(style: Appearance) {
        super.init(frame: NSRect(x: 0, y: 0, width: 198, height: 52))
        wantsLayer = true
        setAccessibilityElement(true)
        setAccessibilityRole(.progressIndicator)
        setAccessibilityLabel(style.l("下载进度", "Download progress"))
        for (index, dot) in dots.enumerated() {
            dot.frame = CGRect(x: CGFloat(index) * 36, y: 10, width: 18, height: 18)
            dot.cornerRadius = 9
            dot.backgroundColor = style.ink.cgColor
            layer?.addSublayer(dot)
        }
    }

    required init?(coder: NSCoder) { return nil }

    func animate(_ running: Bool) {
        guard running else {
            for dot in dots { dot.removeAnimation(forKey: "jump") }
            return
        }
        guard dots.first?.animation(forKey: "jump") == nil else { return }
        let reduce = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        let now = CACurrentMediaTime()
        for (index, dot) in dots.enumerated() {
            let motion = CAKeyframeAnimation(keyPath: reduce ? "opacity" : "transform.translation.y")
            motion.values = reduce ? [1.0, 0.32, 1.0, 1.0] : [0.0, 17.0, 0.0, 0.0]
            motion.keyTimes = [0, 0.15, 0.30, 1]
            motion.timingFunctions = [CAMediaTimingFunction(name: .easeOut), CAMediaTimingFunction(name: .easeIn),
                                      CAMediaTimingFunction(name: .linear)]
            motion.duration = 1.26
            motion.beginTime = dot.convertTime(now, from: nil) + Double(index) * 0.15
            motion.repeatCount = .infinity
            dot.add(motion, forKey: "jump")
        }
    }
}

@MainActor
final class LinkDownloadPanel: NSPanel {
    private let style: Appearance
    private let compact: Bool
    private var settings: LinkDownload.Settings
    private var choosing = false
    private var choices: [StudioButton] = []
    private let mark = NSImageView(frame: .zero)
    private let inputBox = NSView(frame: .zero)
    private let link = NSTextField(frame: .zero)
    private let more = StudioButton(frame: .zero)
    private let mode = StudioSegments(frame: NSRect(x: 14, y: 14, width: 266, height: 40))
    private let folderButton = StudioButton(frame: NSRect(x: 288, y: 14, width: 54, height: 40))
    private let status = NSTextField(wrappingLabelWithString: "")
    private let progress: DownloadDots
    private let start = StudioButton(frame: .zero)
    private let stop = StudioButton(frame: .zero)
    private var process: Process?
    private var workingDirectory: URL?
    private(set) var backgrounded = false
    var busy: Bool { process != nil }
    override var canBecomeKey: Bool { true }

    init(style: Appearance, compact: Bool = false, settings: LinkDownload.Settings = .init()) {
        self.style = style
        self.compact = compact
        self.settings = settings
        progress = DownloadDots(style: style)
        let frame = NSRect(x: 0, y: 0, width: compact ? 444 : 480, height: compact ? 60 : 162)
        super.init(contentRect: frame, styleMask: .borderless, backing: .buffered, defer: false)
        let l = style.l
        title = LeftyCommand.downloadLink.name(style)
        isRestorable = false
        isReleasedWhenClosed = false
        hidesOnDeactivate = false
        level = .floating
        appearance = NSAppearance(named: style.dark ? .darkAqua : .aqua)
        isOpaque = false
        backgroundColor = .clear
        hasShadow = true
        isMovableByWindowBackground = true
        let root = NSView(frame: frame)
        root.roundSurface(18, clip: true)
        root.layer?.backgroundColor = style.paper.cgColor
        root.layer?.borderColor = style.edge.cgColor
        root.layer?.borderWidth = 1
        contentView = root
        root.addSubview(progress)
        NotificationCenter.default.addObserver(self, selector: #selector(refreshAnimation(_:)),
                                               name: NSWindow.didChangeOcclusionStateNotification, object: self)
        link.placeholderString = l("粘贴链接", "Paste a link")
        link.font = .systemFont(ofSize: 18)
        link.setAccessibilityLabel(l("公开链接", "Public link"))
        link.cell?.isScrollable = true
        link.isBordered = false
        link.drawsBackground = false
        link.textColor = style.ink
        more.setSymbol("ellipsis", label: l("下载设置", "Download settings"))
        more.action = #selector(showSettings)
        folderButton.setSymbol("folder", label: l("选择保存文件夹", "Choose download folder"))
        folderButton.action = #selector(chooseFolder)
        mode.style = style
        mode.labelScale = 16.0 / 13
        mode.segmentCount = LinkDownload.Kind.allCases.count
        mode.trackingMode = .selectOne
        mode.segmentDistribution = .fillEqually
        mode.symbols = LinkDownload.Kind.allCases.map(\.symbol)
        mode.setAccessibilityLabel(l("下载类型", "Download type"))
        for kind in LinkDownload.Kind.allCases {
            mode.setLabel(kind.name(style), forSegment: kind.rawValue)
            mode.setToolTip(kind.name(style), forSegment: kind.rawValue)
        }
        mode.selectedSegment = 0
        status.font = .systemFont(ofSize: 15)
        status.textColor = style.secondary
        status.alignment = .center
        start.primary = true
        start.action = #selector(downloadOrHide)
        stop.keyEquivalent = "\u{1b}"
        stop.action = #selector(cancelOrClose)
        for button in [start, stop, more, folderButton] {
            button.style = style
            button.labelScale = 16.0 / 13
            button.isBordered = false
            button.target = self
        }
        if compact {
            collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
            link.placeholderString = l("粘贴链接，按回车", "Paste a link and press Return")
            link.target = self
            link.action = #selector(enterLink)
            for view in [link, status, stop, start, more] as [NSView] { root.addSubview(view) }
            for kind in LinkDownload.Kind.allCases {
                let button = StudioButton(frame: .zero)
                button.tag = kind.rawValue
                button.setSymbol(kind.symbol, label: "\(kind.rawValue + 1)  \(kind.name(style))")
                button.toolTip = button.title + l(" · 点击下载，Esc 返回", " · Download now. Esc to go back.")
                button.style = style
                button.labelScale = 16.0 / 13
                button.isBordered = false
                button.target = self
                button.action = #selector(selectKind(_:))
                button.keyEquivalent = String(kind.rawValue + 1)
                button.keyEquivalentModifierMask = []
                choices.append(button)
                root.addSubview(button)
            }
        } else {
            mark.image = LuobiMark.brand(28, ink: style.ink, label: title)
            mark.toolTip = title
            mark.setAccessibilityLabel(title)
            inputBox.roundSurface(11, clip: true)
            inputBox.layer?.backgroundColor = style.layer.cgColor
            link.frame = NSRect(x: 10, y: 4, width: 432, height: 28)
            inputBox.addSubview(link)
            for view in [mark, inputBox, more, mode, folderButton, status, start, stop] as [NSView] { root.addSubview(view) }
        }
        updateControls()
        initialFirstResponder = link
        center()
    }

    required init?(coder: NSCoder) { return nil }

    @objc private func refreshAnimation(_ notification: Notification? = nil) {
        progress.animate(busy && !backgrounded && isVisible && occlusionState.contains(.visible))
    }

    private func updateControls() {
        link.isEnabled = !busy
        mode.isEnabled = !busy
        more.isEnabled = !busy
        progress.isHidden = !busy
        if busy {
            start.symbolName = nil
            stop.symbolName = nil
            start.title = style.l("后台下载", "Run in Background")
            stop.title = style.l("取消", "Cancel")
            for button in [start, stop] {
                button.setAccessibilityLabel(button.title)
                button.toolTip = button.title
            }
        } else {
            start.setSymbol("arrow.down.to.line", label: style.l("下载", "Download"))
            stop.setSymbol("xmark", label: style.l("关闭", "Close"))
        }
        start.keyEquivalent = busy || compact ? "" : "\r"
        link.isHidden = choosing || busy
        inputBox.isHidden = busy
        folderButton.isHidden = busy
        folderButton.toolTip = folderButton.title + " · " + (settings.folder ?? style.l("下载", "Downloads"))
        mode.isHidden = busy
        more.isHidden = busy || (compact && !choosing)
        start.isHidden = compact && !busy
        stop.isHidden = compact && !busy
        status.isHidden = busy || status.stringValue.isEmpty
        let center = frame.width / 2
        progress.frame.origin = NSPoint(x: center - 99, y: compact ? 73 : 80)
        start.frame = busy ? NSRect(x: center - 46, y: 14, width: 210, height: 40) : NSRect(x: 412, y: 14, width: 54, height: 40)
        stop.frame = busy ? NSRect(x: center - 164, y: 14, width: 106, height: 40) : NSRect(x: 350, y: 14, width: 54, height: 40)
        let extra: CGFloat = status.isHidden ? 0 : 46
        let nextHeight: CGFloat = busy ? (compact ? 148 : 178) : (compact ? 60 : 162) + extra
        if frame.height != nextHeight {
            setFrame(NSRect(x: frame.minX, y: frame.maxY - nextHeight, width: frame.width, height: nextHeight), display: isVisible)
        }
        refreshAnimation()
        if !compact {
            mark.frame = NSRect(x: 16, y: nextHeight - 44, width: 89, height: 30)
            more.frame = NSRect(x: 418, y: nextHeight - 46, width: 48, height: 34)
            inputBox.frame = NSRect(x: 14, y: 66 + extra, width: 452, height: 40)
            status.frame = NSRect(x: 14, y: 59, width: 452, height: 43)
            return
        }
        link.frame = NSRect(x: 18, y: 14 + extra, width: 408, height: 28)
        more.frame = NSRect(x: 384, y: 10 + extra, width: 50, height: 40)
        status.frame = NSRect(x: 14, y: 5, width: 416, height: 40)
        for button in choices {
            button.isHidden = !choosing || busy
            button.isEnabled = !button.isHidden
            button.frame = NSRect(x: 10 + CGFloat(button.tag) * 93, y: 10 + extra, width: 87, height: 40)
        }
    }

    func settingsMenu() -> NSMenu {
        let menu = NSMenu()
        menu.autoenablesItems = false
        menu.font = .systemFont(ofSize: 16)
        @discardableResult func item(_ title: String, action: Selector? = nil) -> NSMenuItem {
            let row = menu.addItem(withTitle: title, action: action, keyEquivalent: "")
            row.target = self
            row.isEnabled = action != nil
            return row
        }
        item(style.l("画质上限", "Video quality limit"))
        for quality in LinkDownload.Quality.allCases {
            let choice = item(quality.name(style), action: #selector(changeQuality(_:)))
            choice.tag = quality.rawValue
            choice.state = quality == settings.quality ? .on : .off
        }
        menu.addItem(.separator())
        item(style.l("保存目录", "Save folder"))
        let path = settings.folder ?? FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask).first?.path
        let name = path.map { URL(fileURLWithPath: $0, isDirectory: true).lastPathComponent } ?? style.l("下载", "Downloads")
        let folder = item(style.l("选择文件夹…", "Choose folder…") + "  " + String(name.prefix(36)), action: #selector(chooseFolder))
        folder.toolTip = path
        folder.image = NSImage(systemSymbolName: "folder", accessibilityDescription: style.l("选择文件夹", "Choose folder"))
        item(style.l("恢复默认「下载」", "Reset to Downloads"), action: #selector(resetFolder)).isEnabled = settings.folder != nil
        return menu
    }

    @objc private func showSettings() {
        guard !busy else { return }
        settingsMenu().popUp(positioning: nil, at: .zero, in: more)
    }

    @objc private func changeQuality(_ sender: NSMenuItem) {
        guard !busy, let quality = LinkDownload.Quality(rawValue: sender.tag) else { return }
        settings.quality = quality
        settings.save()
    }

    @objc private func resetFolder() {
        guard !busy else { return }
        settings.folder = nil
        settings.save()
        status.stringValue = ""
        updateControls()
    }

    @objc private func chooseFolder() {
        guard !busy else { return }
        let picker = NSOpenPanel()
        picker.canChooseDirectories = true
        picker.canChooseFiles = false
        picker.canCreateDirectories = true
        picker.prompt = style.l("选择文件夹", "Choose Folder")
        picker.directoryURL = try? settings.destination()
        picker.beginSheetModal(for: self) { [weak self] response in
            guard response == .OK, let folder = picker.url, folder.isFileURL, let self else { return }
            self.settings.folder = folder.path
            self.settings.save()
            self.status.stringValue = ""
            self.updateControls()
        }
    }

    func reveal() {
        backgrounded = false
        (attachedSheet ?? self).makeKeyAndOrderFront(nil)
        refreshAnimation()
    }

    @objc private func enterLink() { submitLink(link.stringValue) }

    func submitLink(_ text: String) {
        guard compact, !busy, !choosing else { return }
        let input = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard LinkDownload.accepts(input) else {
            status.stringValue = style.l("请输入一个有效的公开链接。", "Enter one public HTTP(S) link.")
            updateControls()
            makeFirstResponder(link)
            return
        }
        makeFirstResponder(nil)
        link.stringValue = input
        choosing = true
        status.stringValue = ""
        updateControls()
    }

    @objc private func selectKind(_ sender: NSButton) {
        guard choosing, !busy, let kind = LinkDownload.Kind(rawValue: sender.tag) else { return }
        mode.selectedSegment = kind.rawValue
        downloadOrHide()
    }

    @objc private func downloadOrHide() {
        if busy {
            backgrounded = true
            progress.animate(false)
            orderOut(nil)
            return
        }
        let input = link.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !busy, let kind = LinkDownload.Kind(rawValue: mode.selectedSegment) else { return }
        guard LinkDownload.accepts(input) else {
            status.stringValue = style.l("请粘贴一个不含账号密码的公开 HTTP(S) 链接。", "Paste one public HTTP(S) link without credentials.")
            updateControls()
            makeFirstResponder(link)
            return
        }
        guard let tool = LinkDownload.binary("yt-dlp"), kind == .subtitles ||
              (LinkDownload.binary("ffmpeg") != nil && LinkDownload.binary("ffprobe") != nil) else {
            status.stringValue = style.l("请安装 yt-dlp。音视频另需 FFmpeg。使用 Homebrew 可运行 brew install yt-dlp ffmpeg",
                                         "Install yt-dlp. Audio and video also need FFmpeg. With Homebrew, run brew install yt-dlp ffmpeg")
            updateControls()
            return
        }
        guard let folder = try? settings.destination() else {
            status.stringValue = style.l("目录不可用，请点 … 重新选择。", "Folder unavailable. Choose another in …")
            updateControls()
            return
        }
        beginDownload(input, kind, tool, folder)
    }

    private func beginDownload(_ input: String, _ kind: LinkDownload.Kind, _ tool: String, _ folder: URL) {
        let stage = folder.appendingPathComponent(".Lefty-\(UUID().uuidString)", isDirectory: true)
        let task = Process()
        task.executableURL = URL(fileURLWithPath: tool)
        task.arguments = kind.arguments(input, quality: settings.quality)
        task.currentDirectoryURL = stage
        task.environment = ["HOME": stage.path, "PATH": "/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin",
                            "LC_ALL": "en_US.UTF-8", "PYTHONNOUSERSITE": "1"]
        task.standardOutput = FileHandle.nullDevice
        let errors = Pipe()
        task.standardError = errors
        task.standardInput = FileHandle.nullDevice
        do {
            try FileManager.default.createDirectory(at: stage, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
            workingDirectory = stage
            try task.run()
            process = task
            status.stringValue = ""
            updateControls()
            Task { [weak self] in
                let failure = await Task.detached(priority: .utility) {
                    let reason = LinkDownload.Failure.read(errors.fileHandleForReading)
                    task.waitUntilExit()
                    return reason
                }.value
                guard let self, self.process === task else { return }
                self.finish(task.terminationStatus == 0, failure, kind, stage, folder)
            }
        } catch {
            status.stringValue = style.l("无法开始，请检查下载工具及目录权限。", "Check the download tools and folder permissions.")
            cleanUp()
        }
    }

    private func finish(_ success: Bool, _ failure: LinkDownload.Failure?, _ kind: LinkDownload.Kind,
                        _ stage: URL, _ folder: URL) {
        defer { cleanUp() }
        guard success else {
            status.stringValue = failure?.message(kind, style) ??
                style.l("下载失败，请检查网络、工具和链接。", "Check the network, tools and public link.")
            return
        }
        do {
            let saved = try LinkDownload.save(kind, from: stage, to: folder)
            if saved.isEmpty {
                status.stringValue = failure?.message(kind, style) ?? kind.unavailable(style)
            } else {
                choosing = false
                if compact { link.stringValue = "" }
                let count = saved.count == 1 ? "one file" : "\(saved.count) files"
                status.stringValue = style.l("已保存 \(saved.count) 个文件至 \(folder.lastPathComponent)。",
                                             "Saved \(count) in \(folder.lastPathComponent).")
                if kind == .all && saved.count == 2 {
                    status.stringValue += style.l("未找到中英文字幕。", " No Chinese or English subtitles found.")
                }
            }
        } catch {
            status.stringValue = style.l("部分文件未能保存，请检查目标文件夹。", "Could not save all files. Check the selected folder.")
        }
    }

    private func cleanUp() {
        process = nil
        if let workingDirectory { try? FileManager.default.removeItem(at: workingDirectory) }
        workingDirectory = nil
        updateControls()
        if compact && !choosing { makeFirstResponder(link) }
    }

    @objc private func cancelOrClose() {
        guard let task = process else {
            if choosing {
                choosing = false
                status.stringValue = ""
                updateControls()
                makeFirstResponder(link)
            } else { close() }
            return
        }
        if task.isRunning {
            let pid = task.processIdentifier
            if pid > 1 && getpgid(pid) == pid { killpg(pid, SIGKILL) }
            else { task.terminate() }
        }
        status.stringValue = style.l("已取消下载。", "Download canceled.")
        cleanUp()
    }

    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown, (firstResponder as? NSTextView)?.hasMarkedText() != true {
            let flags = event.modifierFlags.intersection([.command, .control, .option, .shift])
            if flags == .command && event.charactersIgnoringModifiers == "w" { close(); return }
            if flags.isEmpty && event.keyCode == 53 {
                if !event.isARepeat { cancelOrClose() }
                return
            }
            if flags.isEmpty, choosing, !busy, let key = event.charactersIgnoringModifiers,
               let button = choices.first(where: { $0.keyEquivalent == key }) {
                if !event.isARepeat { selectKind(button) }
                return
            }
        }
        super.sendEvent(event)
    }

    override func cancelOperation(_ sender: Any?) { cancelOrClose() }
    override func close() {
        if busy { cancelOrClose() }
        backgrounded = false
        link.stringValue = ""
        super.close()
    }
}
