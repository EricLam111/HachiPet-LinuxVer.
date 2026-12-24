using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace HachiPet
{
    internal sealed class BridgeMessage
    {
        public string type { get; set; }
        public double[][] rects { get; set; }
        public bool pointer { get; set; }
        public int every { get; set; }
        public double size { get; set; }
        public bool muted { get; set; }
        public string skin { get; set; }
        public string grow { get; set; }
        public bool follow { get; set; }
        public bool toy { get; set; }
        public bool asleep { get; set; }
    }

    internal sealed partial class Pet : FloatingWindow
    {
        private const string Origin = "https://hachipet.example/";
        private const string Page = Origin + "index.html";
        private readonly string webRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web");
        private readonly string shots;
        private readonly SessionPaths paths;
        private readonly Timer watchdog = new Timer { Interval = 30000 };
        private readonly Timer pointer = new Timer { Interval = 16 };
        private readonly Timer agents = new Timer { Interval = 2000 };
        private AgentWatch watch;
        private readonly Timer idleTimer = new Timer { Interval = 400 };

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput
        {
            public uint size;
            public uint tick;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LastInput info);

        private void UpdateIdle()
        {
            if (watch == null || closing) return;
            var info = new LastInput { size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            if (!GetLastInputInfo(ref info)) return;
            uint elapsed = unchecked((uint)Environment.TickCount - info.tick);
            web.ExecuteScriptAsync("PET.user(" + (elapsed / 1000.0).ToString(CultureInfo.InvariantCulture) + ",false)");
        }
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly NotifyIcon tray = new NotifyIcon();
        private BridgeMessage state = new BridgeMessage { follow = true };
        private CoreWebView2Environment environment;
        private CoreWebView2CompositionController controller;
        private CoreWebView2 web;
        private Composition composition;
        private MouseWindow mouse;
        private double scale;
        private bool ready, wantPointer, scanning, sendingPointer, closing;
        private Point? lastPointer;
        private int exitCode;

        [STAThread]
        private static int Main(string[] args)
        {
#if SELFTEST
            if (args.Length != 2 || args[0] != "--selftest") return 2;
            string path = args.Length == 2 ? Path.GetFullPath(args[1]) : null;
            if (path != null)
            {
                Directory.CreateDirectory(path);
                File.WriteAllText(Path.Combine(path, "selftest.txt"), "Starting HachiPet" + Environment.NewLine);
                return Run(path);
            }
#else
            if (args.Length != 0) return 2;
#endif
            // Keep the named handle alive for the entire interactive session.
            // Self-tests use their own profile and never take this lock.
            bool created;
            using (var instance = new System.Threading.Mutex(false, @"Local\HachiPet.Community", out created))
            {
                if (!created) return 0;
                return Run(null);
            }
        }

        private sealed class SessionPaths
        {
            internal readonly string AgentRoot, WebViewRoot;
            internal readonly bool Isolated;

            internal SessionPaths(string agents, string webView, bool isolated)
            {
                AgentRoot = agents;
                WebViewRoot = webView;
                Isolated = isolated;
            }
        }

        private static string TestDirectory(string parent, string name)
        {
            var dir = Directory.CreateDirectory(Path.Combine(parent, name));
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("测试目录不能是链接或联接点。");
            return dir.FullName;
        }

        private static SessionPaths SelectPaths(string shots, string testMode)
        {
            string app = AppDomain.CurrentDomain.BaseDirectory;
            // The automated test always owns its fixtures, even if the switch is inherited.
#if SELFTEST
            if (shots != null)
                return new SessionPaths(CreateTestAgentProfile(shots), TestDirectory(app, "test-profile"), true);
#endif
            if (testMode == "1")
            {
                // Never reuse a previous interactive test's logs or browser state.
                string run = TestDirectory(app, "manual-test-" + Guid.NewGuid().ToString("N"));
                if (Directory.GetFileSystemEntries(run).Length != 0)
                    throw new IOException("隔离测试目录必须为空。");
                return new SessionPaths(TestDirectory(run, "agents"), TestDirectory(run, "webview2"), true);
            }
            if (!string.IsNullOrEmpty(testMode) && testMode != "0")
                throw new ArgumentException("HACHIPET_TEST_MODE 仅接受 0 或 1。");
            return new SessionPaths(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HachiPetCommunity", "profile"), false);
        }

        private static bool SameDirectory(string actual, string expected)
        {
            return !string.IsNullOrEmpty(actual) &&
                string.Equals(Path.GetFullPath(actual).TrimEnd(Path.DirectorySeparatorChar),
                    Path.GetFullPath(expected).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }

        private static int Run(string path)
        {
            SessionPaths selected;
            try
            {
                selected = SelectPaths(path, Environment.GetEnvironmentVariable("HACHIPET_TEST_MODE"));
                if (selected.Isolated)
                    Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", selected.WebViewRoot,
                        EnvironmentVariableTarget.Process);
            }
            catch (Exception ex)
            {
                // No fallback to the user profile if isolated setup fails.
                if (path != null)
                    File.AppendAllText(Path.Combine(path, "selftest.txt"), "FAIL " + ex.Message + Environment.NewLine);
                else MessageBox.Show(ex.Message, "哈基米桌宠", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 3;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var app = new Pet(path, selected))
            {
                Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
                {
                    app.Fail(e.Exception.Message);
                };
                Application.Run(app);
                return app.exitCode;
            }
        }

        private Pet(string path, SessionPaths selected)
        {
            shots = path;
            paths = selected;
            if (shots != null) watch = new AgentWatch(paths.AgentRoot);
            idleTimer.Tick += delegate { UpdateIdle(); };
            Text = "哈基米桌宠";
            Bounds = Desktop.WorkArea();
            watchdog.Tick += delegate { Fail("等待 WebView2、网页 ready 或自测超时。"); };
            agents.Tick += delegate { UpdateAgents(); };
            pointer.Tick += delegate { SendPointer(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                // WS_EX_NOREDIRECTIONBITMAP: only DComp paints. No color key or opaque GDI layer.
                p.ExStyle |= 0x00200000 | Layered | 0x20; // WS_EX_TRANSPARENT
                return p;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            watchdog.Start();
            try
            {
                if (!Desktop.SetLayeredWindowAttributes(Handle, 0, 255, 2)) throw new Win32Exception();
                if (!File.Exists(Path.Combine(webRoot, "index.html"))) throw new FileNotFoundException("缺少 web/index.html");
                CoreWebView2Environment.SetLoaderDllFolderPath(AppDomain.CurrentDomain.BaseDirectory);
                var options = new CoreWebView2EnvironmentOptions();
                options.AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required";
                environment = await CoreWebView2Environment.CreateAsync(null, paths.WebViewRoot, options);
                if (closing) return;
                if (!SameDirectory(environment.UserDataFolder, paths.WebViewRoot))
                    throw new InvalidOperationException("WebView2 未使用指定的隔离目录，已停止。");
                var controllerOptions = environment.CreateCoreWebView2ControllerOptions();
                controllerOptions.IsInPrivateModeEnabled = shots != null;
                controller = await environment.CreateCoreWebView2CompositionControllerAsync(Handle, controllerOptions);
                if (closing) { controller.Close(); return; }
                controller.DefaultBackgroundColor = Color.FromArgb(0, 0, 0, 0);
                controller.ShouldDetectMonitorScaleChanges = false;
                controller.BoundsMode = CoreWebView2BoundsMode.UseRawPixels;
                controller.ZoomFactor = 1;
                mouse = new MouseWindow(controller, shots != null);
                Arrange();
                composition = new Composition(Handle, controller);
                controller.IsVisible = true;
                web = controller.CoreWebView2;
                web.Settings.AreDefaultContextMenusEnabled = false;
                web.Settings.AreDevToolsEnabled = false;
                web.Settings.IsStatusBarEnabled = false;
                web.Settings.IsZoomControlEnabled = false;
                web.Settings.IsPinchZoomEnabled = false;
                web.Settings.AreBrowserAcceleratorKeysEnabled = false;
                web.Settings.AreHostObjectsAllowed = false;
                web.SetVirtualHostNameToFolderMapping("hachipet.example", webRoot, CoreWebView2HostResourceAccessKind.Deny);
                web.NavigationStarting += (s, a) => { a.Cancel = a.Uri != Page; };
                web.NewWindowRequested += (s, a) => { a.Handled = true; };
                web.PermissionRequested += (s, a) => { a.State = CoreWebView2PermissionState.Deny; };
                web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                web.WebResourceRequested += (s, a) =>
                {
                    if (!a.Request.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase))
                        a.Response = environment.CreateWebResourceResponse(null, 403, "Blocked", "");
                };
                web.WebMessageReceived += Receive;
                web.Navigate(Page);
            }
            catch (WebView2RuntimeNotFoundException) { Fail("未找到 Microsoft Edge WebView2 Runtime。"); }
            catch (Exception ex) { Fail(shots == null ? ex.Message : ex.ToString()); }
        }

        private void Arrange()
        {
            if (closing || mouse == null) return;
            Bounds = Desktop.WorkArea();
            scale = Desktop.GetDpiForWindow(Handle) / 96.0;
            controller.RasterizationScale = scale;
            // pet.js plants the feet six CSS pixels above the viewport bottom.
            // Extend only the visual below a bottom taskbar's top edge. The HWND
            // still clips the shadow, and input never extends past the work area.
            var viewport = ClientRectangle;
            if (Bottom < Screen.PrimaryScreen.Bounds.Bottom)
                viewport.Height = (int)Math.Round((Math.Floor(viewport.Height / scale) + 6) * scale);
            controller.Bounds = viewport;
            controller.NotifyParentWindowPositionChanged();
            mouse.LayoutFor(Bounds, scale);
            lastPointer = null;
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // WM_DPICHANGED, WM_DISPLAYCHANGE, WM_SETTINGCHANGE (including the taskbar).
            if ((m.Msg == 0x02E0 || m.Msg == 0x7E || m.Msg == 0x1A) && mouse != null && !closing)
                BeginInvoke((Action)Arrange);
        }

        private void Receive(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (closing || e.Source != Page) return;
            BridgeMessage msg = json.Deserialize<BridgeMessage>(e.WebMessageAsJson);
            if (msg == null) return;
            switch (msg.type)
            {
                case "hit": mouse.SetHits(msg.rects); break;
                case "state": state = msg; break;
                case "want":
                    wantPointer = msg.pointer;
                    pointer.Interval = Math.Max(16, msg.every);
                    RefreshPointer();
                    break;
                case "menu":
                    if (ready && shots == null) BeginInvoke((Action)(() => menu.Show(Cursor.Position)));
                    break;
                case "ready":
                    if (ready) break;
                    ready = true;
                    watchdog.Stop();
                    BeginInvoke((Action)BeginSession);
                    break;
            }
        }

        private void BeginSession()
        {
            if (closing) return;
            mouse.Show(this);
#if SELFTEST
            if (shots != null)
            {
                watchdog.Interval = 120000;
                watchdog.Start();
                SelfTest();
                return;
            }
#endif
            BuildMenu();
            RefreshPointer();
        }

        private void ToggleObservation()
        {
            if (watch != null)
            {
                agents.Stop();
                idleTimer.Stop();
                watch.Dispose();
                watch = null;
                web.ExecuteScriptAsync("PET.stopAgents();PET.user(0,false)");
                return;
            }
            const string note = "本次允许观察 Claude Code 和 Codex 吗？\n\n"
                + "将读取用户目录中 .claude/projects 和 .codex/sessions 下的近期会话日志。"
                + "日志可能包含对话和工具输出，桌宠会在内存里判断任务状态，检查 Claude 消息开头和键鼠空闲时长。"
                + "不会上传或另存日志。\n\n选「停止观察 Agent」或退出即可停止。躲起来或不变长仍会观察。";
            if (MessageBox.Show(note, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            watch = new AgentWatch(paths.AgentRoot);
            UpdateIdle();
            idleTimer.Start();
            agents.Start();
            UpdateAgents();
        }

        private async void UpdateAgents()
        {
            var active = watch;
            if (scanning || closing || active == null) return;
            scanning = true;
            try
            {
                var data = await Task.Run(() => { active.Listen(); return active.PageState(); });
                if (!closing && active == watch) await web.ExecuteScriptAsync("PET.agents(" + data + ")");
            }
            finally { scanning = false; }
        }

        private void RefreshPointer()
        {
            lastPointer = null;
            pointer.Enabled = shots == null && ready && Visible && wantPointer;
            if (pointer.Enabled) SendPointer();
        }

        private async void SendPointer()
        {
            if (sendingPointer || closing) return;
            Point p = PointToClient(Cursor.Position);
            if (lastPointer == p) return;
            lastPointer = p;
            sendingPointer = true;
            try
            {
                // Coalesce on the page's animation frame, including on 30 Hz displays.
                string script = string.Format(CultureInfo.InvariantCulture,
                    "window.hachiPoint=[{0},{1}];", p.X / scale, p.Y / scale) +
                    "if(!window.hachiFrame) window.hachiFrame=requestAnimationFrame(()=>{" +
                    "window.hachiFrame=0;PET.pointer(...window.hachiPoint)})";
                await web.ExecuteScriptAsync(script);
            }
            finally { sendingPointer = false; }
        }

        private void BuildMenu()
        {
            var toy = Command("拿出逗猫棒", () => state.toy ? "PET.toy(false)" : "PET.toy(true)");
            Command("快进看她变长", () => "PET.demo()");
            menu.Items.Add(new ToolStripSeparator());
            var observe = new ToolStripMenuItem("本次观察 Agent…");
            observe.Click += delegate { ToggleObservation(); };
            menu.Items.Add(observe);
            var none = Command("不变长", () => "PET.grow('none')");
            var little = Command("一点点（你走开才长）", () => "PET.grow('little')");
            var free = Command("随便长", () => "PET.grow('free')");
            menu.Items.Add(new ToolStripSeparator());
            var anime = Command("原版", () => "PET.skin('anime')");
            var tang = Command("糖猫玩偶", () => "PET.skin('tang')");
            var sound = Command("出声", () => state.muted ? "PET.mute(false)" : "PET.mute(true)");
            menu.Items.Add(new ToolStripSeparator());
            var small = Command("小只", () => "PET.setSize(0.75)");
            var medium = Command("刚好", () => "PET.setSize(1)");
            var large = Command("大只", () => "PET.setSize(1.4)");
            menu.Items.Add(new ToolStripSeparator());
            Command("叫她回来", () => "PET.home()");
            menu.Items.Add("躲起来 / 出来", null, delegate
            {
                mouse.CancelDrag();
                if (Visible) { mouse.Hide(); controller.IsVisible = false; Hide(); }
                else { Show(); Arrange(); controller.IsVisible = true; mouse.Show(); }
                RefreshPointer();
            });
            menu.Items.Add("退出", null, delegate { Close(); });
            menu.Opening += delegate
            {
                toy.Text = state.toy ? "收起逗猫棒" : "拿出逗猫棒";
                observe.Checked = watch != null;
                observe.Text = watch == null ? "本次观察 Agent…" : "停止观察 Agent";
                none.Checked = state.grow == "none";
                little.Checked = state.grow == "little";
                free.Checked = state.grow == "free";
                anime.Checked = state.skin == "anime";
                tang.Checked = state.skin == "tang";
                sound.Checked = !state.muted;
                small.Checked = state.size == 0.75;
                medium.Checked = state.size == 1 || state.size == 0;
                large.Checked = state.size == 1.4;
            };
            tray.Text = Text;
            tray.ContextMenuStrip = menu;
            using (var image = Image.FromFile(Path.Combine(webRoot, "art", "anime", "sit.png")))
            using (var bitmap = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image, new Rectangle(0, 0, 32, 32));
                }
                IntPtr handle = bitmap.GetHicon();
                try { tray.Icon = (Icon)Icon.FromHandle(handle).Clone(); }
                finally { Desktop.DestroyIcon(handle); }
            }
            tray.Visible = true;
        }

        private ToolStripMenuItem Command(string name, Func<string> call)
        {
            var item = new ToolStripMenuItem(name);
            item.Click += async delegate { await web.ExecuteScriptAsync(call()); };
            menu.Items.Add(item);
            return item;
        }

        private void Fail(string message)
        {
            if (closing) return;
            watchdog.Stop();
            exitCode = 1;
            if (shots == null) MessageBox.Show(message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            else File.AppendAllText(Path.Combine(shots, "selftest.txt"), "FAIL " + message + Environment.NewLine);
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            closing = true;
            watchdog.Dispose();
            pointer.Dispose();
            agents.Dispose();
            idleTimer.Dispose();
            if (watch != null) watch.Dispose();
            tray.Visible = false;
            if (tray.Icon != null) tray.Icon.Dispose();
            tray.Dispose();
            menu.Dispose();
            if (mouse != null) mouse.Dispose();
            if (controller != null)
            {
                controller.RootVisualTarget = null;
                controller.Close();
            }
            if (composition != null) composition.Dispose();
            base.OnFormClosing(e);
        }
    }
}
