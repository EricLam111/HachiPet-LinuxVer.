// 她该待在哪块屏幕、哪块地方：不含菜单栏和 Dock，Dock 在哪边、藏没藏都由系统的 visibleFrame 说了算
import AppKit

struct Screen: Equatable { let id: String, frame: CGRect, room: CGRect }

/// 选中的那块屏幕拔掉了就回主屏；插回来还记得
func pick(_ all: [Screen], _ want: String?) -> Screen? { all.first { $0.id == want } ?? all.first }

/// 另一个程序的窗口把整块屏幕占满、菜单栏也不在了 = 在看全屏（视频、演示、游戏），她该躲开。
/// 只看大小不够：刘海屏上藏了 Dock 再最大化，窗口和全屏一样大，差别只在菜单栏还在不在
func covered(_ s: CGRect, notch: CGFloat, by wins: [CGRect], bars: [CGRect]) -> Bool {
    !bars.contains { $0.intersects(s) } && wins.contains { $0.minX <= s.minX + 1 && $0.maxX >= s.maxX - 1 && $0.maxY >= s.maxY - 1 && $0.minY <= s.minY + notch + 1 }
}

extension App {
    static let key = "screen"
    func screens() -> [Screen] {
        NSScreen.screens.map { s in
            let n = (s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value ?? 0
            let u = CGDisplayCreateUUIDFromDisplayID(n).map { CFUUIDCreateString(nil, $0.takeRetainedValue()) as String } ?? "\(n)"
            return Screen(id: u, frame: s.frame, room: s.visibleFrame)
        }
    }
    func area() -> NSRect { fakeArea ?? pick(screens(), UserDefaults.standard.string(forKey: App.key))?.room ?? NSRect(x: 0, y: 0, width: 1280, height: 720) }
    /// 屏幕、分辨率、Dock 变了就跟过去；有的变化系统不通知，所以定时也看一眼
    func settle() { let a = area(); if win.frame != a { win.setFrame(a, display: true) } }
    @objc func nextScreen() {
        let all = screens(); guard all.count > 1, let now = pick(all, UserDefaults.standard.string(forKey: App.key)), let i = all.firstIndex(of: now) else { return }
        UserDefaults.standard.set(all[(i + 1) % all.count].id, forKey: App.key); settle()
    }

    /// 全屏时躲开。只看窗口的位置和大小（不需要录屏权限，也看不到内容）
    func checkFullscreen() {
        // 平时就把菜单栏藏起来的人，最大化和全屏分不出来：不猜，交给系统（窗口本来就没申请进全屏空间）
        guard !testing, UserDefaults.standard.object(forKey: "_HIHideMenuBar") as? Bool != true,
              let want = pick(screens(), UserDefaults.standard.string(forKey: App.key)), let top = NSScreen.screens.first?.frame.maxY else { return }
        var wins: [CGRect] = [], bars: [CGRect] = []
        for w in CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? [] {
            guard let l = w[kCGWindowLayer as String] as? Int, l == 0 || l == 24, let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b) else { continue }
            if l == 0 { wins.append(r) } else { bars.append(r) }
        }
        let s = CGRect(x: want.frame.minX, y: top - want.frame.maxY, width: want.frame.width, height: want.frame.height)   // 换成左上角为原点
        let full = covered(s, notch: NSScreen.screens.first { $0.frame == want.frame }?.safeAreaInsets.top ?? 0, by: wins, bars: bars)
        fullSeen = full == hiddenByFull ? 0 : fullSeen + 1; if fullSeen < 2 { return }                // 连着两次都这样才动，免得来回闪
        fullSeen = 0; hiddenByFull = full; if full { win.orderOut(nil) } else if !hiddenByUser { win.orderFrontRegardless() }
    }
}
