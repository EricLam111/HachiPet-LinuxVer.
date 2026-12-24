// 哈基米桌宠 · macOS 外壳：一块透明窗口 + 网页渲染，只有点到她身上时才接鼠标
// 和网页怎么对话见 BRIDGE.md；看 Agent 在 agents.swift，菜单在 menu.swift，屏幕和全屏在 screens.swift，人在不在在 presence.swift
import AppKit
import WebKit

final class Files: NSObject, WKURLSchemeHandler {          // pet:// → 包里的 web 目录
    let root = Bundle.main.resourceURL!.appendingPathComponent("web").standardizedFileURL
    let types = ["html": "text/html", "js": "text/javascript", "json": "application/json", "png": "image/png", "m4a": "audio/mp4"]
    func webView(_ w: WKWebView, start t: WKURLSchemeTask) {
        let u = t.request.url!, f = root.appendingPathComponent(u.path).standardizedFileURL.resolvingSymlinksInPath()
        guard u.host == "app", f.path.hasPrefix(root.resolvingSymlinksInPath().path + "/"), let d = try? Data(contentsOf: f) else { t.didFailWithError(URLError(.fileDoesNotExist)); return }
        t.didReceive(HTTPURLResponse(url: u, statusCode: 200, httpVersion: nil, headerFields:
            ["Content-Type": types[f.pathExtension] ?? "application/octet-stream", "Content-Length": "\(d.count)"])!)
        t.didReceive(d); t.didFinish()
    }
    func webView(_ w: WKWebView, stop t: WKURLSchemeTask) {}
}

final class PetView: WKWebView { override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true } }

final class App: NSObject, NSApplicationDelegate, WKScriptMessageHandler, WKNavigationDelegate {
    var win: NSPanel!, web: PetView!, item: NSStatusItem!, rects: [CGRect] = []
    let menu = NSMenu(), queue = DispatchQueue(label: "agents", qos: .utility)
    var state: [String: Any] = [:], wantPointer = false, every = 0.016, sentAt = 0.0, sentP = CGPoint.zero, seenP = CGPoint.zero, movedAt = 0.0, timer: Timer?
    var hiddenByUser = false, hiddenByFull = false, fullSeen = 0, fakeArea: NSRect?, idleTold = (0.0, 0.0), film = false, filmTold = false
    var watch: AgentWatch?
    private var lastState = ""
    private var lastSent = 0.0
    private var scanning = false
    #if SELFTEST
    let testing = true
    #else
    let testing = false
    #endif

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        let local = action.request.url?.absoluteString == "pet://app/index.html"
        decisionHandler(local && action.targetFrame?.isMainFrame == true ? .allow : .cancel)
    }

    func applicationDidFinishLaunching(_ n: Notification) {
        let c = WKWebViewConfiguration()
        c.setURLSchemeHandler(Files(), forURLScheme: "pet")
        c.userContentController.add(self, name: "pet")
        c.mediaTypesRequiringUserActionForPlayback = []
        if testing { c.websiteDataStore = .nonPersistent() }                 // 测试用一次性的存储，碰不到你的设置和纪录
        web = PetView(frame: .zero, configuration: c)
        web.navigationDelegate = self
        web.setValue(false, forKey: "drawsBackground")
        win = NSPanel(contentRect: area(), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        win.isOpaque = false; win.backgroundColor = .clear; win.hasShadow = false; win.hidesOnDeactivate = false
        win.level = .floating; win.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenNone]
        win.ignoresMouseEvents = true; win.contentView = web
        if testing {
            win.alphaValue = 0
            if web.responds(to: NSSelectorFromString("_setWindowOcclusionDetectionEnabled:")) {
                web.setValue(false, forKey: "windowOcclusionDetectionEnabled")
            }
        }
        win.orderFrontRegardless()
        web.load(URLRequest(url: URL(string: "pet://app/index.html")!))
        if !testing { buildMenu(); poll() }
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            self?.settle()
        }
    }
    func hits(_ p: CGPoint) -> Bool { rects.contains { $0.contains(p) } }

    /// 自己去问光标在哪，不装全局鼠标监听：监听会把每次移动都送过来，用户一动鼠标就费电。
    /// 离她远一秒问 5 次，靠近了 30 次，拿着逗猫棒 60 次；光标停住不动就放慢
    func poll() {
        track(); checkIdle(ProcessInfo.processInfo.systemUptime)
        DispatchQueue.main.asyncAfter(deadline: .now() + pace(ProcessInfo.processInfo.systemUptime)) { [weak self] in self?.poll() }
    }
    func pace(_ now: Double) -> Double {
        if !win.isVisible { return 1 }
        if wantPointer, every < 0.02 { return now - movedAt < 3 ? 1.0 / 60 : 0.05 }
        if now - movedAt > 1 { return 0.2 }
        let p = CGPoint(x: seenP.x - win.frame.minX, y: win.frame.maxY - seenP.y)
        return rects.contains { $0.insetBy(dx: -350, dy: -350).contains(p) } ? 1.0 / 30 : wantPointer ? 0.1 : 0.2
    }
    /// 该接鼠标还是该穿透；需要时把位置告诉网页
    func track() { if !testing { track(NSEvent.mouseLocation, down: NSEvent.pressedMouseButtons & 1 == 1) } }
    func track(_ m: CGPoint, down: Bool) {
        let f = win.frame, p = CGPoint(x: m.x - f.minX, y: f.maxY - m.y), now = ProcessInfo.processInfo.systemUptime
        if m != seenP { seenP = m; movedAt = now }
        if wantPointer, p != sentP, now - sentAt >= every - 0.002 { sentAt = now; sentP = p; js("PET.pointer(\(p.x),\(p.y))") }   // 网页说多久要一次就多久给一次
        if down { return }                                     // 拖着的时候不切换
        let through = !hits(p); if win.ignoresMouseEvents != through { win.ignoresMouseEvents = through }
    }
    func userContentController(_ u: WKUserContentController, didReceive m: WKScriptMessage) {
        guard m.frameInfo.isMainFrame, m.frameInfo.request.url?.scheme == "pet",
              m.frameInfo.request.url?.host == "app", let b = m.body as? [String: Any], let t = b["type"] as? String else { return }
        switch t {
        case "hit":
            rects = ((b["rects"] as? [[Double]]) ?? []).filter { $0.count == 4 }.map { CGRect(x: $0[0], y: $0[1], width: $0[2], height: $0[3]) }
            track()
        case "want": wantPointer = b["pointer"] as? Bool ?? false; every = max(16, b["every"] as? Double ?? 16) / 1000; track()
        case "state": state = b
        case "menu": menu.popUp(positioning: nil, at: NSEvent.mouseLocation, in: nil)
        case "ready":
            #if SELFTEST
            let args = CommandLine.arguments
            guard args.count == 3, args[1] == "--selftest" else { exit(2) }
            Task { @MainActor in await selfTest(self, args[2], "all") }
            #else
            startTimer()
            #endif
        default: break
        }
    }

    func js(_ s: String) { web.evaluateJavaScript(s) }

    func setObservation(_ enabled: Bool) {
        guard !testing, enabled != (watch != nil) else { return }
        if enabled {
            let active = AgentWatch()
            idleTold = (0, 0)
            watch = active
            let serial = queue
            queue.async { active.listen(serial) }
            refresh()
        } else if let active = watch {
            watch = nil
            lastState = ""
            queue.async { active.stop() }
            js("PET.stopAgents()")
            js("PET.user(0,false)")
        }
    }

    func startTimer() {
        guard timer == nil else { return }
        timer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in self?.refresh() }
        timer?.tolerance = 0.5
        refresh()
    }

    func refresh() {
        settle()
        checkFullscreen()
        guard let active = watch, !scanning else { return }
        checkFilm()
        scanning = true
        queue.async {
            let state = active.pageState()
            DispatchQueue.main.async {
                self.scanning = false
                guard active === self.watch else { return }
                let now = ProcessInfo.processInfo.systemUptime
                if self.lastState == state && now - self.lastSent < 30 { return }
                self.lastState = state
                self.lastSent = now
                self.js("PET.agents(\(state))")
            }
        }
    }
}

let app = NSApplication.shared, delegate = App()
app.setActivationPolicy(.accessory); app.delegate = delegate; app.run()
