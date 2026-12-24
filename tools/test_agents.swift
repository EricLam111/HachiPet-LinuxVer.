// 看 Agent 的测试（假的会话记录，写在临时目录）：sh tools/test_agents.sh
import Foundation

@main struct T {
    static func main() throws {
        var bad = 0; func ok(_ n: String, _ c: Bool, _ x: Any = "") { print(c ? "  过" : "✗ 没过", n, x); if !c { bad += 1 } }
        let fm = FileManager.default, home = URL(fileURLWithPath: CommandLine.arguments[1]), now = Date().timeIntervalSince1970
        let iso = ISO8601DateFormatter(); iso.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        func ts(_ ago: Double) -> String { iso.string(from: Date(timeIntervalSince1970: now - ago)) }
        let cd = home.appendingPathComponent(".claude/projects/-p"), c = Calendar.current.dateComponents([.year, .month, .day], from: Date())
        let xd = home.appendingPathComponent(String(format: ".codex/sessions/%04d/%02d/%02d", c.year!, c.month!, c.day!))
        for d in [cd, xd] { try fm.createDirectory(at: d, withIntermediateDirectories: true) }
        func put(_ f: URL, _ ls: [String], ago: Double = 0, nl: Bool = true) throws {
            if !fm.fileExists(atPath: f.path) { fm.createFile(atPath: f.path, contents: nil) }
            let h = try FileHandle(forWritingTo: f); try h.seekToEnd(); try h.write(contentsOf: Data((ls.joined(separator: "\n") + (nl ? "\n" : "")).utf8)); try h.close()
            try fm.setAttributes([.modificationDate: Date(timeIntervalSince1970: now - ago)], ofItemAtPath: f.path)
        }
        func user(_ ago: Double, _ t: String = "hi") -> String { "{\"parentUuid\":null,\"isSidechain\":false,\"message\":{\"role\":\"user\",\"content\":\"\(t)\"},\"type\":\"user\",\"timestamp\":\"\(ts(ago))\"}" }
        func bot(_ ago: Double, _ stop: String, _ pad: Int = 0) -> String { "{\"parentUuid\":\"a\",\"isSidechain\":false,\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"\(String(repeating: "x", count: pad))\"}],\"stop_reason\":\"\(stop)\"},\"type\":\"assistant\",\"timestamp\":\"\(ts(ago))\"}" }
        func cx(_ ago: Double, _ t: String, _ p: String, _ pad: Int = 0) -> String { "{\"timestamp\":\"\(ts(ago))\",\"ordinal\":1,\"type\":\"\(t)\",\"payload\":{\"type\":\"\(p)\",\"x\":\"\(String(repeating: "x", count: pad))\"}}" }

        let w = AgentWatch(home: home); func get(_ id: String, _ t: Double = 0) -> AgentRun? { w.scan(now: now + t).first { $0.id == id } }
        let a = cd.appendingPathComponent("aaa.jsonl"); try put(a, [user(300), bot(200, "tool_use")])
        var r = get("aaa"); ok("Claude 开工认得出、起点对", r?.working == true && abs((r?.start ?? 0) - now + 300) < 1)
        try put(a, [user(100, "插一句"), bot(90, "tool_use")]); ok("途中插话不重新计时", abs((get("aaa")?.start ?? 0) - now + 300) < 1)
        try put(a, [String(bot(2, "end_turn").dropLast(9))], ago: -1, nl: false); ok("只写了半行先不算", get("aaa", 1)?.working == true)
        try put(a, [String(bot(2, "end_turn").suffix(9))], ago: -2); ok("半行补全后认得出收工", get("aaa", 2)?.working == false)
        try put(a, [user(0)], ago: -3); r = get("aaa", 3); ok("下一轮重新计时", r?.working == true && abs((r?.start ?? 0) - now) < 1)
        try put(a, [user(0, "[Request interrupted by user]")], ago: -4); ok("被打断算收工", get("aaa", 4)?.working == false)

        // 特别大：开头标记后面压了 30 MB、单行 3 MB
        let big = cd.appendingPathComponent("big.jsonl"); try put(big, (0..<4).map { _ in bot(9000, "end_turn", 3_000_000) } + [user(1200)] + (0..<10).map { bot(1000 - Double($0), "tool_use", 3_000_000) })
        var t0 = Date(); r = get("big"); let first = Date().timeIntervalSince(t0); ok("40 MB 的记录找得到起点", r?.working == true && abs((r?.start ?? 0) - now + 1200) < 1, String(format: "%.0f ms", first * 1000))
        try put(big, [bot(1, "tool_use")], ago: -1); t0 = Date(); _ = get("big", 1); let next = Date().timeIntervalSince(t0); ok("之后只读新增", next < 0.02, String(format: "%.1f ms", next * 1000))

        let x = xd.appendingPathComponent("rollout-x.jsonl"); try put(x, [cx(500, "event_msg", "task_started"), cx(400, "response_item", "message", 2_000_000)])
        r = get("rollout-x"); ok("Codex 开工", r?.working == true && r?.who == "Codex" && abs((r?.start ?? 0) - now + 500) < 1)
        try put(x, [cx(1, "event_msg", "task_complete")], ago: -1); ok("Codex 收工", get("rollout-x", 1)?.working == false)

        // 格式改版：一条标记都认不出，退回"还在写就算在干活"
        let n = cd.appendingPathComponent("new.jsonl"); try put(n, (0..<30).map { "{\"v\":9,\"kind\":\"k\($0)\"}" }); ok("格式变了：还在写就算在干活", get("new")?.working == true); ok("格式变了：停笔 90 秒算收工", get("new", 95)?.working == false)
        try put(cd.appendingPathComponent("bad.jsonl"), ["不是 JSON", "{\"a\":", "\u{0}\u{1}"]); ok("坏行不会崩", get("bad") == nil)
        try put(a, [user(0)], ago: -5); ok("太久没动静不算", get("aaa", 5)?.working == true && get("aaa", 700) == nil)
        try put(a, [user(0)], ago: -6); _ = get("aaa", 6); w.touched([cd.path + "/aaa/subagents/s1.jsonl"]); _ = w.scan(now: now + 600); ok("子任务还在写，主会话就算活着", get("aaa", 900)?.working == true)
        try Data((user(50) + "\n").utf8).write(to: big); r = get("big", 2); ok("文件被重写也不乱", r?.working == true && abs((r?.start ?? 0) - now + 50) < 1)
        try fm.removeItem(at: big); _ = w.scan(now: now + 700); ok("文件没了不会崩，过后就忘掉", get("big", 701) == nil)

        // 验证给页面的消息不会暴露路径、原会话名和正文。
        let marker = cd.appendingPathComponent("private-fixture-name.jsonl")
        try put(marker, [user(5, "synthetic-message-canary")])
        let page = w.pageState()
        ok("页面只收到临时编号和工作状态", page.contains("Claude Code") &&
           !page.contains("private-fixture-name") && !page.contains("synthetic-message-canary") && !page.contains(home.path))
        let link = cd.appendingPathComponent("link.jsonl")
        try fm.createSymbolicLink(at: link, withDestinationURL: marker)
        ok("跳过软链接", get("link") == nil)

        // 真的靠系统通知：写一行，几秒内要能看见
        let q = DispatchQueue(label: "t"), w2 = AgentWatch(home: home); _ = w2.scan(); w2.listen(q); _ = w2.scan(); Thread.sleep(forTimeInterval: 0.5)
        try put(cd.appendingPathComponent("evt.jsonl"), [user(5)]); var got = false; for _ in 0..<40 where !got { Thread.sleep(forTimeInterval: 0.1); got = w2.scan().contains { $0.id == "evt" && $0.working } }
        ok("新会话可见（系统通知或扫描兜底）", got)
        q.sync { w2.stop() }
        exit(bad == 0 ? 0 : 1)
    }
}
