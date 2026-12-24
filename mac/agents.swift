// 经用户本次授权后，读取本地 JSONL 尾部与增量。行可能含正文，
// Claude 的中断和命令需要判断文本前缀。仅把精简后的状态交给界面。
import Foundation

struct AgentRun: Equatable { let id: String, who: String, start: Double, working: Bool }

final class AgentWatch {
    private struct Tail { var who: String, off: UInt64 = 0, mtime = 0.0, born: Double, working: Bool? = nil, start: Double? = nil, lines = 0, known = 0 }
    private let home: URL, iso: ISO8601DateFormatter = { let f = ISO8601DateFormatter(); f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]; return f }()
    private var tails: [String: Tail] = [:], alive: [String: Double] = [:], dirty = Set<String>(), swept = -1e9, stream: FSEventStreamRef?
    private let lock = NSLock()
    let quiet = 11 * 60.0            // 这么久没动静就不算在干活（一条命令最长跑 10 分钟）

    init(home: URL = FileManager.default.homeDirectoryForCurrentUser) { self.home = home }
    private var claudeDir: URL { home.appendingPathComponent(".claude/projects") }
    private var codexDir: URL { home.appendingPathComponent(".codex/sessions") }

    // 会话文件名只留在原生侧，传给本地页面的编号只在本次观察中有效。
    private var aliases: [String: String] = [:]
    func pageState() -> String {
        let runs = scan()
        let current = Set(runs.map { $0.who + "/" + $0.id })
        aliases = aliases.filter { current.contains($0.key) }
        let list = runs.map { run -> [String: Any] in
            let key = run.who + "/" + run.id
            let id = aliases[key] ?? UUID().uuidString
            aliases[key] = id
            return ["id": id, "who": run.who, "start": run.start, "working": run.working]
        }
        guard let data = try? JSONSerialization.data(withJSONObject: list, options: .sortedKeys) else { return "[]" }
        return String(decoding: data, as: UTF8.self)
    }

    // 监听、读取和销毁都在同一个串行队列上完成。
    func stop() {
        if let active = stream {
            FSEventStreamStop(active)
            FSEventStreamInvalidate(active)
            FSEventStreamRelease(active)
            stream = nil
        }
        aliases.removeAll()
        tails.removeAll()
        alive.removeAll()
        lock.lock()
        dirty.removeAll()
        lock.unlock()
    }

    private func insideHome(_ file: URL) -> Bool {
        let base = home.standardizedFileURL.path + "/"
        let path = file.standardizedFileURL.path
        guard path.hasPrefix(base) else { return false }
        let relative = String(path.dropFirst(base.count))
        let expected = home.resolvingSymlinksInPath().appendingPathComponent(relative)
        return file.resolvingSymlinksInPath().path == expected.path
    }

    /// 开始听文件变化；不调也能用，那样 scan 每次都全查一遍
    func listen(_ q: DispatchQueue) {
        let roots = [claudeDir, codexDir].filter { insideHome($0) }.map { $0.path }
        guard !roots.isEmpty else { return }
        var c = FSEventStreamContext(version: 0, info: Unmanaged.passUnretained(self).toOpaque(), retain: nil, release: nil, copyDescription: nil)
        let cb: FSEventStreamCallback = { _, info, _, paths, _, _ in
            let me = Unmanaged<AgentWatch>.fromOpaque(info!).takeUnretainedValue()
            me.touched((unsafeBitCast(paths, to: NSArray.self) as? [String]) ?? [])
        }
        let flags = FSEventStreamCreateFlags(kFSEventStreamCreateFlagFileEvents | kFSEventStreamCreateFlagUseCFTypes)
        stream = FSEventStreamCreate(nil, cb, &c, roots as CFArray, FSEventStreamEventId(kFSEventStreamEventIdSinceNow), 1.5, flags)
        if let s = stream {
            FSEventStreamSetDispatchQueue(s, q)
            if !FSEventStreamStart(s) {
                FSEventStreamInvalidate(s)
                FSEventStreamRelease(s)
                stream = nil
            }
        }
    }
    func touched(_ paths: [String]) { lock.lock(); for p in paths where p.hasSuffix(".jsonl") { dirty.insert(p) }; lock.unlock() }

    /// 最近有动静的会话
    func scan(now: Double = Date().timeIntervalSince1970) -> [AgentRun] {
        lock.lock(); let d = dirty; dirty = []; lock.unlock()
        if stream == nil || now - swept > 60 || now < swept { swept = now; sweep(now) }       // 每分钟全查一遍兜底：跨天的新目录、漏掉的通知
        alive = alive.filter { now - $0.value < quiet }
        for p in d {
            let u = URL(fileURLWithPath: p)
            let parts = u.pathComponents
            if p.hasPrefix(claudeDir.path + "/") {
                let depth = parts.count - claudeDir.pathComponents.count
                if depth == 4 && parts[parts.count - 2] == "subagents" {
                    alive[parts[parts.count - 3]] = now
                } else if depth == 2 {
                    look(u, "Claude Code", now)
                }
            } else if p.hasPrefix(codexDir.path + "/"), parts.count == codexDir.pathComponents.count + 4 {
                look(u, "Codex", now)
            }
        }
        tails = tails.filter { now - seen($0.key, $0.value) < quiet }
        return tails.compactMap { run($0.key, $0.value, now) }.sorted { $0.id < $1.id }
    }
    private func name(_ p: String) -> String { ((p as NSString).lastPathComponent as NSString).deletingPathExtension }
    private func seen(_ p: String, _ t: Tail) -> Double { max(t.mtime, alive[name(p)] ?? 0) }
    private func run(_ p: String, _ t: Tail, _ now: Double) -> AgentRun? {
        if let w = t.working { return AgentRun(id: name(p), who: t.who, start: t.start ?? t.born, working: w) }
        // 一条标记都认不出（多半是记录格式改版了）：退一步，看它是不是还在往里写
        guard t.lines >= 20, t.known == 0 else { return nil }
        return AgentRun(id: name(p), who: t.who, start: t.born, working: now - t.mtime < 90)
    }

    private func sweep(_ now: Double) {
        for d in list(claudeDir) { for f in list(d) { look(f, "Claude Code", now) } }
        for back in [0.0, 1.0] {
            let c = Calendar.current.dateComponents([.year, .month, .day], from: Date(timeIntervalSince1970: now - back * 86400))
            for f in list(codexDir.appendingPathComponent(String(format: "%04d/%02d/%02d", c.year!, c.month!, c.day!))) { look(f, "Codex", now) }
        }
    }
    private func list(_ u: URL) -> [URL] {
        guard insideHome(u) else { return [] }
        return (try? FileManager.default.contentsOfDirectory(at: u, includingPropertiesForKeys: [.contentModificationDateKey], options: .skipsHiddenFiles)) ?? [] }

    private func look(_ f: URL, _ who: String, _ now: Double) {
        guard f.pathExtension == "jsonl",
              let attrs = try? FileManager.default.attributesOfItem(atPath: f.path),
              attrs[.type] as? FileAttributeType == .typeRegular,
              var m = attrs[.modificationDate] as? Date else { return }
        if m.timeIntervalSince1970 > now { m = Date(timeIntervalSince1970: now) }
        let mt = m.timeIntervalSince1970; guard now - mt < quiet else { return }
        var t = tails[f.path] ?? Tail(who: who, born: mt); if t.off > 0, t.mtime == mt { return }
        guard insideHome(f) else { return }
        t.mtime = mt; read(f, &t); tails[f.path] = t
    }

    /// 第一次见：从末尾往回找，直到找着这一轮的开头；以后只读新增的部分
    private func read(_ f: URL, _ t: inout Tail) {
        guard let h = try? FileHandle(forReadingFrom: f) else { return }
        defer { try? h.close() }
        guard let end = try? h.seekToEnd() else { return }
        if end < t.off { t.off = 0; t.working = nil; t.start = nil }       // 文件被重写过
        if t.off > 0, end - t.off < 64_000_000 { eat(h, t.off, end, false, &t); return }
        for size in [256_000, 4_000_000, 64_000_000] as [UInt64] {
            var n = t; n.working = nil; n.start = nil
            eat(h, end > size ? end - size : 0, end, end > size, &n)
            if end <= size || size == 64_000_000 || (n.working != nil && (n.start != nil || n.working == false)) { t = n; return }
        }
    }
    private func eat(_ h: FileHandle, _ from: UInt64, _ end: UInt64, _ cut: Bool, _ t: inout Tail) {
        try? h.seek(toOffset: from)
        guard end > from, let d = try? h.read(upToCount: Int(end - from)) else { return }
        guard let stop = d.lastIndex(of: 10) else { if !cut { t.off = from }; return }        // 最后半行留到下次
        t.off = from + UInt64(stop - d.startIndex) + 1
        var a = d.startIndex; if cut { a = (d.firstIndex(of: 10) ?? stop) + 1 }                // 开头半行不要
        while a <= stop {
            let b = d[a...].firstIndex(of: 10) ?? stop; let line = d[a..<b]; a = b + 1
            if line.isEmpty { continue }; t.lines += 1
            guard let (w, begins, at) = t.who == "Codex" ? codex(line) : claude(line) else { continue }
            t.known += 1
            if w, t.working == false || (t.working == nil && begins) { t.start = at }          // 途中插话不重新计时
            t.working = w
        }
    }

    private func time(_ s: Any?) -> Double? { (s as? String).flatMap { iso.date(from: $0)?.timeIntervalSince1970 } }
    private func json(_ l: Data) -> [String: Any]? { try? JSONSerialization.jsonObject(with: l) as? [String: Any] }
    private func has(_ l: Data, _ s: String) -> Bool { l.range(of: Data(s.utf8)) != nil }

    /// (在干活吗, 是不是新一轮的开头, 什么时候)；nil = 与开工收工无关
    private func codex(_ l: Data) -> (Bool, Bool, Double?)? {
        let head = l.prefix(300)                                             // 类型都写在行首，几 MB 的图片行不用解析
        if has(head, "\"type\":\"response_item\"") {
            let s = String(decoding: head.prefix(80), as: UTF8.self).components(separatedBy: "\"timestamp\":\""); return (true, false, s.count > 1 ? time(s[1].components(separatedBy: "\"")[0]) : nil)
        }
        guard l.count < 65536 || has(head, "\"event_msg\""), let d = json(l), d["type"] as? String == "event_msg", let p = d["payload"] as? [String: Any], let k = p["type"] as? String else { return nil }
        switch k {
        case "task_started", "turn_started": return (true, true, time(d["timestamp"]))
        case "task_complete", "turn_complete", "turn_aborted": return (false, false, time(d["timestamp"]))
        default: return nil
        }
    }
    private func claude(_ l: Data) -> (Bool, Bool, Double?)? {
        guard l.count < 65536 || has(l.prefix(40), "\"parentUuid\""), let d = json(l) else { return nil }
        if d["isSidechain"] as? Bool == true || d["isMeta"] as? Bool == true { return nil }
        guard let m = d["message"] as? [String: Any] else { return nil }
        let at = time(d["timestamp"])
        if d["type"] as? String == "assistant" { return (!["end_turn", "stop_sequence", "max_tokens", "refusal"].contains(m["stop_reason"] as? String ?? ""), false, at) }
        guard d["type"] as? String == "user" else { return nil }
        var text = m["content"] as? String
        if let c = m["content"] as? [[String: Any]] {
            if c.contains(where: { $0["type"] as? String == "tool_result" }) { return (true, false, at) }
            text = c.first { $0["type"] as? String == "text" }?["text"] as? String
        }
        if text?.hasPrefix("[Request interrupted") == true { return (false, false, at) }
        if text?.hasPrefix("<local-command") == true || text?.hasPrefix("<command-name>") == true { return nil }
        return (true, true, at)
    }
}
