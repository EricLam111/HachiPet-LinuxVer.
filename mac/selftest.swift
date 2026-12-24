// HachiPet --selftest <目录>：向自己的窗口发鼠标事件，走一遍 点 → 拎 → 松手 → Agent 干活 → 逗猫棒 → 睡觉，并截图；外壳那半在 selftest_shell.swift
// 全程静音，设置和纪录用一次性的存储。只编入自测版。
import AppKit
import WebKit

@MainActor func selfTest(_ app: App, _ dir: String, _ part: String) async {
    let win = app.win!, web = app.web!, H = win.frame.height; var bad = 0
    func js(_ s: String) async -> Any? { try? await web.evaluateJavaScript(s) }
    func wait(_ s: Double) async { try? await Task.sleep(nanoseconds: UInt64(s * 1e9)) }
    func check(_ n: String, _ ok: Bool, _ x: String = "") { print(ok ? "  过" : "✗ 没过", n, x); fflush(stdout); if !ok { bad += 1 } }
    func send(_ t: NSEvent.EventType, _ x: Double, _ y: Double) {
        let e = NSEvent.mouseEvent(with: t, location: NSPoint(x: x, y: H - y), modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
                                   windowNumber: win.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1)!
        win.sendEvent(e)
    }
    func shot(_ n: String) async {
        let c = WKSnapshotConfiguration(); c.afterScreenUpdates = false
        guard let i = try? await web.takeSnapshot(configuration: c), let t = i.tiffRepresentation,
              let p = NSBitmapImageRep(data: t)?.representation(using: .png, properties: [:]) else { check("截图 " + n, false); return }
        try? p.write(to: URL(fileURLWithPath: dir + "/\(n).png"))
    }
    func num(_ s: String) async -> Double { (await js(s) as? NSNumber)?.doubleValue ?? .nan }
    func look() async -> String { await js("PET.look()") as? String ?? "?" }

    check("默认无会话观察", app.watch == nil)
    await wait(1.5)
    let snd = await js("PET.sound.state+' '+PET.sound.loaded") as? String ?? "?"; check("台词齐", snd.hasSuffix(" 10"), snd)
    _ = await js("PET.mute(true);PET.setSize(1);PET.skin('anime');PET.home()"); await wait(0.8)
    var now = Date().timeIntervalSince1970
    func agents(_ l: [(String, Double, Bool)]) async { _ = await js("PET.agents([" + l.enumerated().map { "{id:'\($0)',who:'\($1.0)',start:\(now - $1.1),working:\($1.2)}" }.joined(separator: ",") + "])") }
    // 用窗口内的合成拖拽覆盖完整事件链；同一轮再次推送工作状态，不能把她叫起来。
    for skin in ["anime", "tang"] {
        _ = await js("PET.skin('\(skin)')")
        _ = await js("PET.grow('little'); PET.user(0,false); PET.home()")
        await agents([("Codex", 500, true), ("Claude Code", 200, true)])
        await wait(1.5)
        let x = await num("PET.body.H.x")
        let y = await num("PET.body.H.y - 50")
        let currentSkin = await js("PET.cfg.skin") as? String
        check("\(skin) 正在工作", await look() == "noodle_work" && currentSkin == skin, "")
        send(.leftMouseDown, x, y)
        for i in 1...12 {
            send(.leftMouseDragged, x - Double(i), y + Double(i) * 8)
            await wait(0.02)
        }
        await wait(0.1)
        check("\(skin) 向下拖动时能抓住", await js("PET.body.mode") as? String == "held", "")
        send(.leftMouseUp, x - 12, y + 96)
        await wait(1)
        await agents([("Codex", 500, true), ("Claude Code", 200, true)])
        await wait(1)
        let result = await js("[PET.body.mode, PET.brain.tucked, PET.brain.working().length, localStorage.getItem('grow')].join(' ')") as? String
        check("\(skin) 下拖松手后保持坐姿，两个任务继续，长度设置没变", result == "sit true 2 little", result ?? "?")
        await shot("14_下拖收起_\(skin)")
    }
    if part == "tuck" { exit(bad == 0 ? 0 : 1) }
    _ = await js("PET.agents([]); PET.grow('little'); PET.skin('anime'); PET.home()")
    await wait(0.8)
    if part != "play" { await shellTest(app, check, shot, agents) }
    if part != "shell" {
    await shot("1_坐")
    let x = await num("PET.body.F.x"), y = H - 70
    check("命中区只盖住她", app.hits(CGPoint(x: x, y: y)) && !app.hits(CGPoint(x: x, y: 200)) && !app.hits(CGPoint(x: 100, y: y)), "\(app.rects)")
    send(.leftMouseDown, x, y); await wait(0.05); send(.leftMouseUp, x, y); await wait(0.2)
    check("点一下会笑", await look() == "sit_happy"); await wait(2)
    send(.leftMouseDown, x, y)
    for i in 1...30 { send(.leftMouseDragged, x, y - Double(i) * 12); await wait(0.016) }
    await wait(0.6); let r1 = await num("PET.ratio()"); check("拎起来变长条", await look() == "noodle_held", "\(r1)"); await shot("2_拎")
    for i in 1...30 { send(.leftMouseDragged, x - Double(i) * 6, y - 360 - Double(i) * 11); await wait(0.016) }
    await wait(0.6); let r2 = await num("PET.ratio()"); check("越拉越长", r2 > r1 + 0.5, "\(r2)"); await shot("3_超长")
    send(.leftMouseUp, x - 180, y - 690); await wait(0.1); check("松手先愣住", await look() == "noodle_free"); await shot("4_松手")
    await wait(1.6); check("弹回来坐好", await js("PET.body.mode") as? String == "sit"); await shot("5_坐回")

    let tall = "PET.body.size/PET.body.dim.nat"
    // 从这组任务开始计时，避免前面测试的耗时让 30 秒的短任务跨过 45 秒起身线。
    now = Date().timeIntervalSince1970
    _ = await js("PET.grow('little');PET.user(0,false);PET.home();PET.pointer(40,40)"); await agents([("Claude Code", 30, true)]); await wait(0.5); check("刚开工先不动", await js("PET.body.mode") as? String == "sit")
    await agents([("Claude Code", 200, true)]); await wait(3); check("干活就站起来敲电脑", await look() == "noodle_work"); await shot("6_干活")
    let g = app.rects; check("干活时只有头挡鼠标", g.count == 1 && g[0].height < 200, "\(g)")
    await agents([("Claude Code", 9000, true), ("Codex", 300, true)]); _ = await js("PET.brain.grown=9000"); await wait(1.5); let t1 = await num(tall); check("有人在用电脑：干两个半小时也不超过封顶", t1 < 0.9, "\(t1) 个身长")
    // 走开：先看真的在慢慢长，再把长度拨到快倒挂，免得真等一分钟
    _ = await js("PET.user(600,false)"); await wait(1.5); let t2 = await num(tall); check("人走开了：慢慢长", t2 > t1 + 0.02 && t2 < t1 + 0.3, "\(t2)")
    _ = await js("PET.brain.grown=1500;PET.body.grow.L=PET.body.grow.track.up+PET.body.grow.track.arc+40"); await wait(1); let t3 = await num(tall)
    check("长过屏幕顶、倒挂", await look() == "hang", "\(t3)"); await shot("7_倒挂")
    _ = await js("PET.pointer(PET.body.F.x,600)"); await wait(0.6); check("光标碰到长身子会让开", await js("document.body.classList.contains('see')") as? Bool == true)
    _ = await js("PET.pointer(40,40);PET.user(0,false)"); var took = 0.0; while took < 4, await num(tall) > 0.9 { await wait(0.05); took += 0.05 }
    check("一动键鼠：2 秒内收回", took < 2, String(format: "%.2f 秒", took)); await wait(0.2); await shot("8_收回")
    let hx = await num("PET.body.H.x"), hy = await num("PET.body.H.y-50"); send(.leftMouseDown, hx, hy); await wait(0.05); send(.leftMouseUp, hx, hy); await wait(1)
    check("点一下头：坐下，这一轮不长了", await js("PET.body.mode+' '+PET.brain.tucked") as? String == "sit true")
    await agents([("Claude Code", 9000, false), ("Codex", 300, false)]); await wait(7)
    check("收工报信", await js("PET.body.mode+document.getElementById('say').className") as? String == "sitpill on", await js("document.getElementById('say').textContent") as? String ?? ""); await shot("8_报信")
    // 按住头拖：还是拎
    _ = await js("PET.brain.fold=null;PET.brain.cool=0"); await agents([("Codex", 500, true)]); await wait(2.5); let kx = await num("PET.body.H.x"), ky = await num("PET.body.H.y-50")
    send(.leftMouseDown, kx, ky); for i in 1...20 { send(.leftMouseDragged, kx - Double(i) * 8, ky - Double(i) * 10); await wait(0.016) }; await wait(0.2); check("站着时按住拖：拎起来", await js("PET.body.mode") as? String == "held"); send(.leftMouseUp, kx - 160, ky - 200); await wait(1)
    await agents([]); _ = await js("PET.pointer(\(x - 260),160);PET.toy(true)"); await wait(0.1)
    check("逗猫棒要光标", app.wantPointer)
    for i in 1...75 { _ = await js("PET.pointer(\(x - 260 + 120 * sin(Double(i) * 0.13)),\(170 + 40 * cos(Double(i) * 0.2)))"); await wait(0.016) }
    check("站起来够逗猫棒", await look() == "noodle_reach"); await shot("9_逗猫")
    for _ in 1...40 where await num("PET.brain.hug") <= 0 { await wait(0.1) }
    await wait(1.0); check("抓到抱住", await look() == "sit_hug"); await shot("10_抱住")
    _ = await js("PET.toy(false);PET.brain.hug=0;PET.brain.last=null;PET.brain.idle=9999"); await wait(0.6); check("闲久了睡着", await look() == "sit_sleep"); await shot("11_睡觉")
    }
    exit(bad == 0 ? 0 : 1)
}
