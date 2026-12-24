using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace HachiPet
{
    internal sealed partial class Pet
    {
        private void Log(string line)
        {
            File.AppendAllText(Path.Combine(shots, "selftest.txt"), line + Environment.NewLine);
        }

        private void Check(string title, bool ok)
        {
            Log((ok ? "PASS " : "FAIL ") + title);
            if (!ok) exitCode = 1;
        }

        private async Task<double> Number(string script)
        {
            string result = await web.ExecuteScriptAsync(script);
            if (result == "null") throw new InvalidDataException("Expected a number from " + script);
            return json.Deserialize<double>(result);
        }

        private async Task<bool> WaitFor(string condition, int timeout = 2500, Func<bool> hostReady = null)
        {
            Stopwatch clock = Stopwatch.StartNew();
            bool pendingMessage = false;
            do
            {
                // ExecuteScriptAsync and WebMessageReceived complete independently.
                // Require both sides to agree in one poll, within the original deadline.
                if (await web.ExecuteScriptAsync("Boolean(" + condition + ")") == "true")
                {
                    if (hostReady == null || hostReady()) return true;
                    if (!pendingMessage)
                        Log("Waiting for host message: " + condition + ", toy=" + state.toy +
                            ", pointer=" + wantPointer + ", interval=" + pointer.Interval);
                    pendingMessage = true;
                }
                await Task.Delay(50);
            } while (clock.ElapsedMilliseconds < timeout);
            return false;
        }

        private async Task Shot(string name)
        {
            using (var stream = new MemoryStream())
            {
                await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
                stream.Position = 0;
                using (var frame = new Bitmap(stream))
                {
                    if (frame.Width != ClientSize.Width || frame.Height < ClientSize.Height)
                        throw new InvalidDataException("Unexpected capture size " + frame.Size);
                    using (var image = frame.Clone(ClientRectangle, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        image.Save(Path.Combine(shots, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        CheckPixels(name, image);
                    }
                }
            }
        }

        private void CheckPixels(string name, Bitmap image)
        {
            // Check more than the corners: a completely blank GPU frame must fail.
            int solid = 0, transparent = 0, soft = 0;
            for (int y = 0; y < image.Height; y += 4)
            {
                for (int x = 0; x < image.Width; x += 4)
                {
                    int alpha = image.GetPixel(x, y).A;
                    if (alpha == 0) transparent++;
                    else if (alpha >= 250) solid++;
                    else soft++;
                }
            }
            Check(name + " 有角色、透明背景和半透明像素",
                image.Size == ClientSize && transparent > image.Width * image.Height / 32 &&
                solid > 100 && soft > 5 && image.GetPixel(0, 0).A == 0);
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);

        private static bool Matches(IntPtr dc, Point p, Color color)
        {
            uint pixel = GetPixel(dc, p.X, p.Y);
            if (pixel == uint.MaxValue) throw new InvalidOperationException("Desktop pixel unavailable");
            return Math.Abs((int)(pixel & 255) - color.R) < 12 &&
                Math.Abs((int)((pixel >> 8) & 255) - color.G) < 12 &&
                Math.Abs((int)((pixel >> 16) & 255) - color.B) < 12;
        }

        // WebView snapshots alone cannot detect an opaque host or a missing DComp tree.
        // Probe just two points over our own panel. Never save desktop pixels.
        private async Task CheckComposition(Point inside, Point outside)
        {
            using (var panel = new FloatingWindow())
            {
                panel.Bounds = Rectangle.FromLTRB(outside.X - 24, inside.Y - 90, inside.X + 80, inside.Y + 40);
                panel.Show();
                if (!SetWindowPos(panel.Handle, Handle, 0, 0, 0, 0, 0x13)) // NOMOVE | NOSIZE | NOACTIVATE
                    throw new InvalidOperationException("Test panel z-order");
                foreach (Color color in new[] { Color.FromArgb(32, 50, 76), Color.FromArgb(204, 240, 214) })
                {
                    panel.BackColor = color;
                    panel.Refresh();
                    await Task.Delay(200);
                    bool routed = Desktop.WindowFromPoint(outside) == panel.Handle &&
                                  Desktop.WindowFromPoint(inside) == mouse.Handle;
                    IntPtr dc = GetDC(IntPtr.Zero);
                    try
                    {
                        Check("桌面合成与穿透 " + color.Name, routed && Matches(dc, outside, color) && !Matches(dc, inside, color));
                    }
                    finally { ReleaseDC(IntPtr.Zero, dc); }
                }
            }
        }

        private Point Pixels(double x, double y)
        {
            return new Point((int)Math.Round(x * scale), (int)Math.Round(y * scale));
        }

        private void SendMouse(int message, double x, double y)
        {
            Point point = Pixels(x, y);
            int packed = (point.X & 0xffff) | (point.Y << 16);
            IntPtr keys = message == MouseWindow.LeftUp ? IntPtr.Zero : new IntPtr(1);
            Desktop.SendMessage(mouse.Handle, message, keys, new IntPtr(packed));
        }

        private async Task Pull(double x, double y, double endX, double endY)
        {
            for (int i = 1; i <= 30; i++)
            {
                double t = i / 30.0;
                SendMouse(MouseWindow.MoveMouse, x + (endX - x) * t, y + (endY - y) * t);
                await Task.Delay(16);
            }
            await Task.Delay(500);
        }

        private async Task ExerciseMouse()
        {
            double x = await Number("PET.body.F.x"), floor = await Number("PET.body.floor");
            double y = floor - 65;
            double head = await Number("PET.body.dim.head");
            double minimumY = head + 24;
            double high = Math.Max(minimumY, floor - 690);
            double low = floor - Math.Min(385, (floor - high) * 0.58);
            double left = x - Math.Min(160, x * 0.4);
            Point inside = PointToScreen(Pixels(x, y)), outside = PointToScreen(Pixels(20, y));
            IntPtr through = Desktop.WindowFromPoint(outside);
            Check("真实命中窗口只盖她", Desktop.WindowFromPoint(inside) == mouse.Handle &&
                through != mouse.Handle && through != Handle && !mouse.Region.IsVisible(Pixels(x, 20)));
            bool taskbarBelow = Bottom < Screen.PrimaryScreen.Bounds.Bottom;
            double gap = ClientSize.Height - floor * scale;
            Log("Foot gap in physical pixels: " + gap + ", bottom taskbar: " + taskbarBelow);
            Check("主屏工作区和脚底位置", Bounds == Desktop.WorkArea() &&
                Math.Abs(gap - (taskbarBelow ? 0 : 6 * scale)) <= Math.Ceiling(scale));
            Check("DPI 与 CSS 像素一致", Math.Abs(await Number("devicePixelRatio") - scale) < 0.01);
            await Shot("1_坐");
            await CheckComposition(inside, PointToScreen(Pixels(x - 140, y)));

            IntPtr foreground = Desktop.GetForegroundWindow();
            SendMouse(MouseWindow.LeftDown, x, y);
            await Task.Delay(60);
            SendMouse(MouseWindow.LeftUp, x, y);
            Check("点一下会笑", await WaitFor("PET.look()==='sit_happy' && !PET.body.pull"));
            Check("点按不抢焦点", foreground == Desktop.GetForegroundWindow());
            await Shot("1b_点");
            await Task.Delay(1700);

            SendMouse(MouseWindow.LeftDown, x, y);
            await Pull(x, y, x, low);
            double first = await Number("PET.ratio()");
            Check("拎起来 " + first.ToString("F2"), await WaitFor("PET.look()==='noodle_held'"));
            await Shot("2_拎");
            await Pull(x, low, left, high);
            double second = await Number("PET.ratio()");
            Check("越拉越长 " + second.ToString("F2"), second > first + 0.5 && await WaitFor("PET.body.mode==='held'"));
            Check("拖动中命中区保持不变", mouse.Region.IsVisible(Pixels(x, y)));
            await Shot("3_超长");
            SendMouse(MouseWindow.LeftUp, left, high);
            Check("松手先愣住", await WaitFor("PET.look()==='noodle_free'", 750));
            await Shot("4_松手");
            Check("弹回坐好", await WaitFor("PET.body.mode==='sit' && !PET.body.pull", 4000));
            await Task.Delay(700);
            await Shot("5_坐回");
        }

        private async Task ExerciseBridge()
        {
            await web.ExecuteScriptAsync("PET.pointer(30,30); PET.agents([{id:'a',who:'Claude Code',start:Date.now()/1000-5,working:true}])");
            await Task.Delay(350);
            Check("刚开工先坐着", await WaitFor("PET.body.mode==='sit'"));
            await web.ExecuteScriptAsync("PET.agents([{id:'a',who:'Claude Code',start:Date.now()/1000-200,working:true}])");
            Check("工作时站起来", await WaitFor("PET.look()==='noodle_work'", 10000));
            await Task.Delay(1800);
            await Shot("6_干活");
            await web.ExecuteScriptAsync("PET.agents([{id:'a',who:'Claude Code',start:Date.now()/1000-1100,working:true}," +
                "{id:'b',who:'Codex',start:Date.now()/1000-300,working:true}])");
            await web.ExecuteScriptAsync("PET.user(600,false);PET.brain.grown=1800;" +
                "PET.body.grow.L=PET.body.grow.track.up+PET.body.grow.track.arc+40");
            Check("长过屏幕顶倒挂", await WaitFor("PET.look()==='hang'", 10000));
            await Task.Delay(1400);
            Check("干活时只有头挡鼠标", wantPointer &&
                mouse.Region.IsVisible(Pixels(await Number("PET.body.H.x"), await Number("PET.body.H.y"))) &&
                !mouse.Region.IsVisible(Pixels(await Number("PET.body.F.x"), await Number("PET.body.floor-45"))));
            await Shot("7_倒挂");
            await web.ExecuteScriptAsync("PET.pointer(PET.body.F.x,PET.body.floor-80)");
            Check("碰到身体会让开", await WaitFor("document.body.classList.contains('see')"));
            await web.ExecuteScriptAsync("PET.pointer(30,30); PET.agents([...PET.brain.runs.values()].map(a=>({...a,working:false})))");
            Check("收工报信", await WaitFor("PET.body.mode==='sit' && document.querySelector('#say.on')", 15000));
            await Task.Delay(500);
            await Shot("8_报信");
            await web.ExecuteScriptAsync("PET.agents([]);PET.pointer(PET.body.F.x,Math.max(40,PET.body.floor-510));PET.toy(true)");
            Check("逗猫棒开启并请求光标", await WaitFor("PET.look()==='noodle_reach' && PET.toyNow.on",
                hostReady: () => state.toy && wantPointer && pointer.Interval == 16));
            Log("Toy bridge: toy=" + state.toy + ", pointer=" + wantPointer + ", interval=" + pointer.Interval + " ms");
            await Task.Delay(150);
            await Shot("9_逗猫");
            Check("抓到玩具", await WaitFor("PET.look()==='sit_hug'", 6000));
            await Task.Delay(600);
            await Shot("10_抱住");
            await web.ExecuteScriptAsync("PET.toy(false);PET.brain.hug=0;PET.brain.idle=9999");
            Check("睡着", await WaitFor("PET.look()==='sit_sleep'",
                hostReady: () => !state.toy && state.asleep && !wantPointer));
            await Task.Delay(500);
            await Shot("11_睡觉");
        }

        private void CheckSessionPaths()
        {
            string app = AppDomain.CurrentDomain.BaseDirectory;
            Check("自测使用独立模拟日志和 InPrivate 配置", paths.Isolated &&
                SameDirectory(Path.GetDirectoryName(paths.AgentRoot), Path.Combine(shots, "fixtures")) &&
                SameDirectory(paths.WebViewRoot, Path.Combine(app, "test-profile")) &&
                web.Profile.IsInPrivateModeEnabled);
            Check("WebView2 实际目录与进程级指定目录一致",
                SameDirectory(Environment.GetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER"), paths.WebViewRoot) &&
                SameDirectory(environment.UserDataFolder, paths.WebViewRoot));

            // Test only the interactive path selector. No second app, controller or input.
            var probe = SelectPaths(null, "1");
            string run = Path.GetDirectoryName(probe.AgentRoot);
            bool bounded = probe.Isolated && SameDirectory(Path.GetDirectoryName(run), app) &&
                Path.GetFileName(run).StartsWith("manual-test-", StringComparison.Ordinal) &&
                SameDirectory(probe.AgentRoot, Path.Combine(run, "agents")) &&
                SameDirectory(probe.WebViewRoot, Path.Combine(run, "webview2")) &&
                !SameDirectory(probe.WebViewRoot, paths.WebViewRoot);
            Check("隔离验收的会话和 WebView2 目录各自独立且位于程序目录内", bounded);
            if (!bounded) throw new InvalidDataException("拒绝扫描隔离范围外的目录。");
            using (var empty = new AgentWatch(probe.AgentRoot))
            {
                empty.Listen();
                Check("隔离验收目录为空且会话扫描结果为空",
                    Directory.GetFileSystemEntries(probe.AgentRoot).Length == 0 &&
                    Directory.GetFileSystemEntries(probe.WebViewRoot).Length == 0 && empty.Scan().Count == 0);
            }
            // Remove only the empty directories created by this probe, never their contents.
            Directory.Delete(probe.AgentRoot);
            Directory.Delete(probe.WebViewRoot);
            Directory.Delete(run);
            bool rejected = false;
            try { SelectPaths(null, "invalid"); }
            catch (ArgumentException) { rejected = true; }
            Check("无效隔离开关被拒绝", rejected);
        }

        private async void SelfTest()
        {
            try
            {
                Log("Windows " + Environment.OSVersion.Version + " x64, WebView2 " + environment.BrowserVersionString);
                Log("DPI " + Desktop.GetDpiForWindow(Handle) + ", scale " + scale.ToString("P0") + ", work area " + Bounds);
                Log("HachiPet.exe " + new FileInfo(Application.ExecutablePath).Length + " bytes");
                CheckSessionPaths();
                Check("十句语音解码", await WaitFor("PET.sound.loaded===10", 10000));
                await web.ExecuteScriptAsync("PET.mute(true);PET.follow(true);PET.setSize(1);PET.home()");
                await Task.Delay(1500);
                Check("收到静音和跟随设置", state.muted && state.follow);
                await web.ExecuteScriptAsync("PET.skin('tang')");
                Check("换到糖猫", await WaitFor("PET.cfg.skin==='tang'", hostReady: () => state.skin == "tang"));
                await web.ExecuteScriptAsync("PET.skin('anime')");
                Check("换回原版", await WaitFor("PET.cfg.skin==='anime'", hostReady: () => state.skin == "anime"));
                await MeasureIdle();
                await ExerciseMouse();
                await ExerciseBridge();
                Log(exitCode == 0 ? "PASS all" : "FAIL see above");
                Close();
            }
            catch (Exception ex) { Fail(ex.ToString()); }
        }

        private sealed class Usage
        {
            public DateTime Start;
            public double CpuSeconds;
            public long WorkingSet, Private;
        }

        private Dictionary<int, Usage> Sample(int host)
        {
            var values = new Dictionary<int, Usage>();
            var ids = environment.GetProcessInfos().Select(p => (int)p.ProcessId).Concat(new[] { host }).Distinct();
            foreach (int id in ids)
            {
                try
                {
                    using (var process = Process.GetProcessById(id))
                    {
                        values[id] = new Usage { Start = process.StartTime, CpuSeconds = process.TotalProcessorTime.TotalSeconds,
                            WorkingSet = process.WorkingSet64, Private = process.PrivateMemorySize64 };
                    }
                }
                catch (ArgumentException) { } // A subprocess may exit during enumeration.
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
            return values;
        }

        // Exercise the actual watcher and parser without opening personal session files.
        private static string CreateTestAgentProfile(string output)
        {
            string root = Path.Combine(output, "fixtures", Guid.NewGuid().ToString("N"));
            string claude = Path.Combine(root, ".claude", "projects", "selftest");
            string codex = Path.Combine(root, ".codex", "sessions",
                DateTime.Now.ToString("yyyy/MM/dd", System.Globalization.CultureInfo.InvariantCulture));
            Directory.CreateDirectory(claude);
            Directory.CreateDirectory(codex);
            string stamp = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllText(Path.Combine(claude, "test-claude.jsonl"),
                "{\"timestamp\":\"" + stamp + "\",\"type\":\"assistant\",\"message\":{\"stop_reason\":\"end_turn\"}}\n");
            File.WriteAllText(Path.Combine(codex, "test-codex.jsonl"),
                "{\"timestamp\":\"" + stamp + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\"}}\n");
            return root;
        }

        private async Task MeasureIdle()
        {
            // Keep the normal two-second polling interval and feed the page an empty list.
            var fixtures = await Task.Run(() => { watch.Listen(); return watch.Scan(); });
            Check("独立测试目录的 Claude Code 和 Codex 日志标记", fixtures.Count == 2 &&
                fixtures.Any(a => a.id == "test-claude" && a.who == "Claude Code" && !a.working) &&
                fixtures.Any(a => a.id == "test-codex" && a.who == "Codex" && a.working));
            await Task.Delay(2000); // Exclude the first log scan and let audio suspend.
            using (var host = Process.GetCurrentProcess())
            {
                var before = Sample(host.Id);
                Stopwatch elapsed = Stopwatch.StartNew();
                for (int i = 0; i < 5; i++)
                {
                    await Task.Delay(2000);
                    await Task.Run(() => { watch.Listen(); return watch.Scan(); });
                    await web.ExecuteScriptAsync("PET.agents([])");
                }
                var after = Sample(host.Id);
                double seconds = elapsed.Elapsed.TotalSeconds;
                var stable = before.Keys.Intersect(after.Keys).Where(id => before[id].Start == after[id].Start).ToArray();
                Check("空闲进程采样完整", stable.Contains(host.Id) && stable.Length > 1 &&
                    stable.Length == before.Count && stable.Length == after.Count);
                foreach (bool total in new[] { false, true })
                {
                    int[] ids = stable.Where(id => total || id == host.Id).ToArray();
                    double cpu = ids.Sum(id => after[id].CpuSeconds - before[id].CpuSeconds) / seconds / Environment.ProcessorCount;
                    Log(string.Format("{0} ({1} processes, {2:F2}s): CPU {3:P3}, working set {4:F2} MiB, private bytes {5:F2} MiB",
                        total ? "Host + WebView2" : "Host", ids.Length, seconds, cpu,
                        ids.Sum(id => after[id].WorkingSet) / 1048576.0, ids.Sum(id => after[id].Private) / 1048576.0));
                }
            }
        }
    }
}
