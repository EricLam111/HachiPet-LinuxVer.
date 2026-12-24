// 用户在不在：键鼠静了多久、是不是在放视频 / 演示。都不需要额外授权，只读系统状态
import AppKit
import IOKit.pwr_mgt

struct Awake: Equatable { let app: String, type: String, name: String }      // 谁、用什么理由不让电脑休息

/// 在放视频 / 演示吗：同一个 App 既不让屏幕熄、又在出声；或者理由里直接写着视频、演示。
/// 不能只看"不让屏幕熄"：有的写代码软件一直挂着它
func watching(_ l: [Awake]) -> Bool {
    let screen = l.filter { ($0.type.contains("DisplaySleep") || $0.type.contains("NoDisplay")) && !$0.type.hasPrefix("Internal") }, loud = Set(l.filter { $0.name.contains("audio") && $0.type.contains("SystemSleep") }.map(\.app))
    return screen.contains { a in loud.contains(a.app) || ["video", "playback", "presentation", "slideshow", "视频", "放映", "演示"].contains { a.name.lowercased().contains($0) } }
}
/// 键鼠静了多久这个数，什么时候值得告诉网页：它自己会往上数，只有对不上了才说；人回来了要立刻说
func idleNews(told: Double, real: Double) -> Bool { real < told - (told > 60 ? 1 : 15) || real > told + 15 }

extension App {
    static func idle() -> Double { CGEventSource.secondsSinceLastEventType(.hidSystemState, eventType: CGEventType(rawValue: ~0)!) }

    /// 跟着问光标的节奏一起看（一秒至少 5 次），所以人一回来 0.2 秒内她就知道
    func checkIdle(_ now: Double) {
        guard !testing, watch != nil else { return }
        let real = App.idle(), told = idleTold.0 + now - idleTold.1
        if idleTold.1 == 0 || idleNews(told: told, real: real) || film != filmTold { idleTold = (real, now); filmTold = film; js("PET.user(\(real),\(film))") }
    }
    /// 每 2 秒跟着看 Agent 一起看一眼
    func checkFilm() { film = watching(App.awake()) }
    static func awake() -> [Awake] {
        var d: Unmanaged<CFDictionary>?; guard IOPMCopyAssertionsByProcess(&d) == kIOReturnSuccess, let all = d?.takeRetainedValue() as? [NSNumber: [[String: Any]]] else { return [] }
        return all.flatMap { pid, l in l.compactMap { a in
            guard let t = a["AssertType"] as? String, let n = a["AssertName"] as? String else { return nil }
            let who = (a["AssertionOnBehalfOfPID"] as? NSNumber)?.int32Value ?? pid.int32Value                                   // 系统的声音服务是替别人挂的
            return Awake(app: bundle(who), type: t, name: n)
        } }
    }
    /// 进程属于哪个 App：网页内核、播放器的子进程都算到最外层那个 .app
    static func bundle(_ pid: Int32) -> String {
        var b = [CChar](repeating: 0, count: 4096); guard proc_pidpath(pid, &b, 4096) > 0 else { return "\(pid)" }
        let p = String(cString: b); return p.range(of: ".app/").map { String(p[..<$0.lowerBound]) } ?? p
    }
}
