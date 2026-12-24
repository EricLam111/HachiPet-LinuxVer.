// 自测的外壳那半：穿透切换、给网页递光标、换屏幕 / 分辨率 / Dock、全屏判断、皮肤
import AppKit
import WebKit

@MainActor func shellTest(_ app: App, _ ck: (String, Bool, String) -> Void, _ shot: (String) async -> Void, _ agents: ([(String, Double, Bool)]) async -> Void) async {
    let win = app.win!, web = app.web!; func check(_ n: String, _ ok: Bool, _ x: String = "") { ck(n, ok, x) }
    func js(_ s: String) async -> Any? { try? await web.evaluateJavaScript(s) }
    func num(_ s: String) async -> Double { (await js(s) as? NSNumber)?.doubleValue ?? .nan }
    func wait(_ s: Double) async { try? await Task.sleep(nanoseconds: UInt64(s * 1e9)) }
    // 窗口里的点 → 整个桌面的坐标，和真鼠标走同一段换算
    func at(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: win.frame.minX + x, y: win.frame.maxY - y) }
    func onHer() async -> CGPoint { at(await num("PET.body.F.x"), Double(win.frame.height) - 60) }

    _ = await js("PET.brain.wake();PET.home()"); await wait(0.5)
    let her = await onHer(), away = at(300, 300)
    app.track(away, down: false); check("光标在别处：点得到后面的窗口", win.ignoresMouseEvents, "")
    app.track(her, down: false); check("光标到她身上：接住鼠标", !win.ignoresMouseEvents, "")
    app.track(away, down: true); check("拖着的时候滑出去也不松手", !win.ignoresMouseEvents, "")
    app.track(away, down: false); check("松开后马上放行", win.ignoresMouseEvents, "")
    // 问光标的快慢：远了慢、近了快、停住放慢
    let t = ProcessInfo.processInfo.systemUptime; app.track(away, down: false); let far = app.pace(t); app.track(her, down: false); let near = app.pace(t), still = app.pace(t + 5); app.track(away, down: false)
    check("离得远问得慢，靠近了问得快", far == 0.2 && near < 0.04 && still == 0.2, "")

    // 光标限流：一口气动 200 次，网页只该收到几次，最后停的位置要补上
    _ = await js("window._n=0;window._p=PET.pointer;PET.pointer=(x,y)=>{window._n++;window._x=x;window._p(x,y)}")
    app.wantPointer = true; app.every = 0.1; for i in 0..<200 { app.track(at(Double(i), 100), down: false); if i % 20 == 0 { await wait(0.01) } }
    await wait(0.15); app.track(at(777, 100), down: false); await wait(0.05); let n = await num("window._n"), stop = await num("window._x"); check("鼠标猛动时不刷屏", n >= 1 && n <= 5 && stop == 777, "200 次 → \(Int(n)) 次")
    _ = await js("PET.pointer=window._p"); app.wantPointer = false

    // 躲起来（熄屏、锁屏走的是同一个"看不见"信号）：一帧都不画，出来接着动
    _ = await js("window._f=0;window._g=PET.brain.step;PET.brain.step=function(...a){window._f++;return window._g.apply(this,a)}")
    win.orderOut(nil); await wait(0.5); let f0 = await num("window._f"); await wait(1.2); let f1 = await num("window._f"); win.orderFrontRegardless(); await wait(1); let f2 = await num("window._f")
    check("看不见时一帧都不画，出来接着动", f1 == f0 && f2 > f1 + 4, "藏着 \(Int(f1 - f0)) 帧，出来 1 秒 \(Int(f2 - f1)) 帧"); _ = await js("PET.brain.step=window._g")

    // 换屏幕 / 改分辨率 / Dock 换边：窗口跟过去，她还踩在底边、靠着墙、点得中
    let full = app.area()
    for (name, r) in [("Dock 在右边", NSRect(x: full.minX, y: full.minY, width: full.width - 90, height: full.height)),
                      ("Dock 在左边", NSRect(x: full.minX + 90, y: full.minY, width: full.width - 90, height: full.height)),
                      ("小分辨率", NSRect(x: full.minX, y: full.minY, width: 1024, height: 640))] {
        app.fakeArea = r; app.settle(); await wait(0.6)
        let w = await num("innerWidth"), foot = await num("PET.body.F.y"), h = await num("innerHeight"), gap = await num("PET.body.w-PET.body.F.x-PET.body.dim.side")
        app.track(await onHer(), down: false); let got = !win.ignoresMouseEvents; app.track(at(200, 200), down: false)
        check("\(name)：跟过去、踩底边、靠墙、点得中", win.frame == r && w == r.width && abs(foot - (h - 6)) < 1 && abs(gap) < 2 && got && win.ignoresMouseEvents, "宽 \(w) 离墙 \(gap)")
        if name == "小分辨率" { _ = await js("PET.grow('free');PET.brain.cool=0"); await agents([("Codex", 2000, true)]); await wait(4.5); check("小屏上也倒挂得下", await js("PET.look()") as? String == "hang", "头底 \(await num("PET.body.H.y+PET.body.dim.head")) / \(h)"); await shot("12_小屏倒挂") }
    }
    app.fakeArea = nil; app.settle(); await wait(0.5); check("换回来", win.frame == full, "")
    await agents([]); _ = await js("PET.stopAgents()"); await wait(1)

    let a = Screen(id: "a", frame: .init(x: 0, y: 0, width: 1512, height: 982), room: .init(x: 0, y: 60, width: 1512, height: 889)), b = Screen(id: "b", frame: .init(x: -1920, y: 0, width: 1920, height: 1080), room: .init(x: -1920, y: 0, width: 1920, height: 1055))
    check("选中的屏幕拔了回主屏，插回来还认得", pick([a, b], "b") == b && pick([a], "b") == a && pick([a, b], nil) == a && pick([], "b") == nil, "")
    let s = CGRect(x: 0, y: 0, width: 1512, height: 982), zoom = CGRect(x: 0, y: 33, width: 1512, height: 949), bar = CGRect(x: 0, y: 0, width: 1512, height: 33)
    check("全屏认得出，最大化不误判", covered(s, notch: 32, by: [s], bars: []) && covered(s, notch: 32, by: [zoom], bars: []) && !covered(s, notch: 32, by: [zoom], bars: [bar]) && !covered(s, notch: 32, by: [], bars: []) && !covered(s, notch: 0, by: [zoom], bars: []), "")

    // 人在不在：放视频的判断、空闲时间什么时候值得说
    let ed = Awake(app: "/Applications/Editor", type: "NoDisplaySleepAssertion", name: "Electron"), song = Awake(app: "/Applications/Music", type: "PreventUserIdleSystemSleep", name: "com.apple.audio.BuiltInSpeakerDevice.context")
    let film = Awake(app: "/Applications/Bili", type: "NoDisplaySleepAssertion", name: "Electron"), sound = Awake(app: "/Applications/Bili", type: "PreventUserIdleSystemSleep", name: "com.apple.audio.BuiltInSpeakerDevice.context")
    check("只听歌、只挂着编辑器不算放视频", !watching([ed, song])); check("放视频、放演示认得出", watching([ed, song, film, sound]) && watching([Awake(app: "c", type: "NoDisplaySleepAssertion", name: "Video Wake Lock")]))
    check("人回来了立刻告诉网页，平时不啰嗦", idleNews(told: 200, real: 0.1) && !idleNews(told: 5, real: 0.1) && idleNews(told: 20, real: 0.1) && !idleNews(told: 100, real: 100.2))
    // 皮肤：来回换，贴图和切割线一起换，不丢位置
    for k in ["tang", "anime", "tang"] {
        _ = await js("PET.skin('\(k)')"); await wait(1)
        check("换皮肤 \(k)", await js("PET.cfg.skin") as? String == k && app.state["skin"] as? String == k, "")
    }
    await shot("13_糖猫"); _ = await js("PET.skin('没有这套')"); await wait(1); check("皮肤名不认识就用原版", await js("PET.cfg.skin") as? String == "anime", "")
}
