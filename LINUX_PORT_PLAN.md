# HachiPet Linux (Ubuntu · C11) 移植方案与 Agent 接力指南

> **跨机器接力背景（Context Handoff）**
> - **上游仓库**：`Hajimi0721owo/HachiPet`（`0.3 源码预览版`）
> - **当前 Fork**：`EricLam111/HachiPet-LinuxVer.`
> - **目标平台与技术栈**：**Ubuntu Desktop (22.04 / 24.04+ LTS)** · **纯 C11 + GTK3 + WebKit2GTK (`webkit2gtk-4.1`)**
> - **核心维护策略**：**零侵入上游文件**。所有 Linux 原生外壳代码均放在独立的 `linux/` 目录下，完全复用上游 `web/` 与 `tools/stage.py`，不修改 `web/` 任何一行代码，确保后续 `git pull --rebase upstream main` 永远零冲突。

---

## 0. 切换到 Ubuntu 后的一键启动 Prompt（直接复制给 Agent）

切换到 Ubuntu 机器（或绑定本仓库的 Remote Agent）后，将以下指令发给 Agent 即可直接接着开工：

```text
请先完整阅读仓库根目录的 LINUX_PORT_PLAN.md，以及 AGENTS.md、BRIDGE.md、BUILD.md。
目标是在不修改 web/ 和 tools/stage.py 的前提下，按 LINUX_PORT_PLAN.md 的架构与里程碑（M1 -> M5），
用 C11 + GTK3 + WebKit2GTK 4.1 在 linux/ 目录下实现 Ubuntu 版哈基米桌宠。
先检查当前 Ubuntu 系统的显示协议（Wayland / X11）、显卡驱动与编译依赖，按阶段构建并完成自测。
严格遵守 AGENTS.md 的隐私边界（默认关闭 Agent 观察、每次启动需本次确认、严禁向页面传递真实路径或对话正文）。
```

---

## 1. 为什么 `web/` 可以零修改直接跑在 Linux 上

1. **JS 桥接原生兼容 WebKitGTK**：
   `web/pet.js` 第 10 行写的是：
   ```js
   const host = window.webkit?.messageHandlers?.pet ?? window.chrome?.webview;
   ```
   Linux 的 `WebKit2GTK` 通过 `webkit_user_content_manager_register_script_message_handler(ucm, "pet")` 注册后，页面内天然存在 `window.webkit.messageHandlers.pet.postMessage(...)`，与 macOS `WKWebView` 完全一致。
2. **自定义协议与 CSP 天然匹配**：
   `web/index.html` 的 CSP 允许 `'self'` 与 `pet://app`（`script-src 'self' pet://app; connect-src 'self' pet://app; img-src 'self' pet://app`）。在 `WebKitWebContext` 中通过 `webkit_web_context_register_uri_scheme(ctx, "pet", ...)` 将 `pet://app/*` 映射到本地打包后的 `web/` 目录，即可在不启动任何本地 HTTP 端口的情况下加载 ES Module、PNG 贴图与 `.m4a` 语音。
3. **资源打包脚本现成可用**：
   `python3 tools/stage.py build/linux/app/web` 会自动校验两套皮肤（`anime` 12 张、`tang` 11 张）、10 句语音及全部许可证文件，并将其复制到 `build/linux/app/`。

---

## 2. Ubuntu 依赖清单与环境注意事项

### 2.1 编译与运行依赖（Ubuntu 22.04 / 24.04 / 26.04）

```bash
sudo apt update
sudo apt install -y \
  build-essential pkg-config python3 \
  libgtk-3-dev libwebkit2gtk-4.1-dev \
  libx11-dev libxext-dev libxss-dev \
  libayatana-appindicator3-dev \
  gstreamer1.0-plugins-good gstreamer1.0-plugins-bad gstreamer1.0-libav

# 可选：若也在 KDE Plasma Wayland / Hyprland / Sway 等支持 wlr-layer-shell 的桌面运行
sudo apt install -y libgtk-layer-shell-dev
```

> **注意**：
> - Ubuntu 24.04 已移除旧版 `libwebkit2gtk-4.0-dev`，统一使用 **`webkit2gtk-4.1`**（Ubuntu 22.04 与 24.04 均内置 `webkit2gtk-4.1`）。
> - **`.m4a` 语音解码**：`web/voice/*.m4a` 为 AAC 编码，由 Web Audio API `AudioContext.decodeAudioData` 解码；WebKitGTK 底层依赖 GStreamer 的 `good` + `bad` / `libav` 插件，缺少时 10 句台词会静默跳过（程序合成的啵/弹簧音效仍会响）。
> - **NVIDIA + Wayland 透明 WebGL 兼容**：部分 NVIDIA 专有驱动在 Wayland 下运行透明 WebKitGTK + WebGL 2 会出现黑底或花屏。`linux/main.c` 应在 `gtk_init` 前检测：若用户未显式设置 `WEBKIT_DISABLE_DMABUF_RENDERER` 且检测到 `/proc/driver/nvidia/version`（或传入 `--no-dmabuf` 参数），自动执行 `setenv("WEBKIT_DISABLE_DMABUF_RENDERER", "1", 0)`。

---

## 3. Ubuntu 显示服务架构设计（最核心难点：GNOME Wayland vs X11 vs Layer-Shell）

Ubuntu 默认桌面是 **GNOME (Mutter) on Wayland**（同时默认启用 **XWayland**），也有用户使用 **Ubuntu on Xorg (X11)** 或 **KDE / Hyprland / Sway**。

### 3.1 为什么不能在 GNOME Wayland 上裸跑纯 Wayland `GtkWindow`？
- GNOME 的 Mutter **不支持 `zwlr_layer_surface_v1`（`gtk-layer-shell`）**。
- 在纯 Wayland `xdg_toplevel` 下，客户端无法调用 `gtk_window_move()` 定位到屏幕工作区，无法可靠维持全局 `keep_above` 置顶，也无法把未聚焦窗口铺满屏幕做局部输入穿透。

### 3.2 双后端自适应方案（Dual-Backend Runtime Selection）
在 `linux/main.c` 调用 `gtk_init()` **之前**按以下优先级选择后端：

1. **原生 Wayland Layer-Shell 模式**（适用于 KDE Plasma Wayland、Hyprland、Sway 等）：
   - 条件：`getenv("WAYLAND_DISPLAY") != NULL`，且编译/动态加载了 `libgtk-layer-shell`（可先检测合成器或初始化后检查 `gtk_layer_is_supported()`；若不支持则回退到模式 2，可通过启动前检测 `XDG_CURRENT_DESKTOP` 为 `GNOME`/`ubuntu:GNOME` 直接走模式 2）。
   - 实现：`gtk_layer_init_for_window()`，层级设为 `GTK_LAYER_SHELL_LAYER_OVERLAY`，四边贴合（Top/Bottom/Left/Right anchor = `TRUE`），`exclusive_zone = 0`（自动避让面板工作区），键盘交互设为 `GTK_LAYER_SHELL_KEYBOARD_MODE_NONE`，点击穿透通过 `gdk_window_input_shape_combine_region()` 更新 `wl_surface.set_input_region`。
2. **X11 / XWayland 模式**（适用于 **Ubuntu 默认 GNOME Wayland** 及 **Ubuntu on Xorg / i3 / Xfce**）：
   - 在 `gtk_init()` 前调用 **`gdk_set_allowed_backends("x11")`**。
   - 在 Ubuntu GNOME Wayland 下，窗口自动通过系统自带的 **XWayland** 运行，Mutter 对 XWayland 窗口完整支持：
     - `gdk_monitor_get_workarea()` 获取扣除顶部栏和左侧 Dock 后的精确工作区；
     - `gtk_window_move()` + `gtk_window_resize()` 精确铺满工作区；
     - `gdk_screen_get_rgba_visual()` + `webkit_web_view_set_background_color(..., rgba(0,0,0,0))` 实现完美透明合成；
     - `gtk_window_set_keep_above(win, TRUE)` + `gtk_window_stick(win)` + `gtk_window_set_skip_taskbar_hint(win, TRUE)` + `gtk_window_set_skip_pager_hint(win, TRUE)` + `gtk_window_set_accept_focus(win, FALSE)` 实现无任务栏图标、跨工作区常驻置顶且点击不抢焦点；
     - `gdk_window_input_shape_combine_region()`（底层 `XShape` `ShapeInput`）动态设置 `hit.rects`，猫身以外的点击可**直接穿透到底层原生 Wayland 窗口与 XWayland 窗口**。

### 3.3 窗口外全局光标追踪（`want` -> `PET.pointer(x, y)`）在 Ubuntu 上的处理
网页仅在两种情况下请求 `want: { pointer: true, every }`：
1. **拿着大肥鱼逗猫棒**（`every = 16ms`）：鱼跟随鼠标在屏幕上移动；
2. **AI 干活猫变长后**（`every = 100ms`）：鼠标靠近长条猫身时猫身变 `16%` 半透明（`.see`），不挡视线。

实现策略：
- **Xorg 原生会话**：`XQueryPointer()` 随时可读全局精确坐标，与 macOS/Windows 体验 100% 一致。
- **按住左键拖拽拎起猫时**：WebKit / X11 隐式指针抓取（implicit button grab）在 XWayland 下**能持续收到全屏拖拽坐标**，拎起变长与往下拖收起完全正常。
- **GNOME Wayland (XWayland) 下的逗猫棒模式增强**：在 GNOME Wayland 下，当光标悬停在纯原生 Wayland 窗口上时，XWayland 不会收到坐标更新。为了保证逗猫棒流畅跟随：
  - 平时仅使用 `XQueryPointer()`（光标经过桌面/XWayland 窗口或猫附近时自动更新）；
  - 当 `state.toy == true`（拿出逗猫棒期间，且 `pet.js` 3 分钟不动会自动收起），可选把输入区域扩为工作区（左键点在 `hit.rects` 外时立刻收起逗猫棒，避免卡住桌面点击），或保持轻量 `XQueryPointer` 轮询并在文档中注明 Wayland 安全限制。

---

## 4. 目录结构与 C 模块划分（`linux/`）

严格对标 `mac/`（`main.swift`、`menu.swift`、`agents.swift`、`presence.swift`、`screens.swift`、`selftest.swift`、`build.sh`）：

```text
linux/
├── build.sh          # 构建脚本（支持普通构建与 --test 隔离自测构建，不发起任何网络下载）
├── hachipet.h        # 公共结构体、常量与跨模块函数声明
├── main.c            # 入口、单实例锁、后端选择、WebKit2GTK 初始化、pet:// 协议与 JS 桥接
├── window.c          # 透明窗口、工作区/多屏跟随、XShape/Cairo 点击穿透、全屏避让、光标轮询
├── menu.c            # 右键 GtkMenu + Ubuntu AppIndicator 顶栏托盘图标 + 观察权限弹窗
├── presence.c        # GDBus Mutter IdleMonitor / ScreenSaver 空闲时间与视频播放抑制检测
├── agents.c          # inotify + 增量字节流 JSONL 解析器（Claude Code & Codex，严格隐私隔离）
└── selftest.c        # -DSELFTEST 编译的自动化解析测试与透明窗口/皮肤切换/语音解码图形自测
```

### 4.1 `linux/build.sh` 规范
- 默认输出到 `build/linux/app/`（测试版输出到 `build/linux/test/`）；若目标目录已存在则报错退出（与 `mac/build.sh`、`win/build.cmd` 一致，防止脏文件混入）。
- 第一步运行 `python3 tools/stage.py "build/linux/$mode/web"` 复制并校验全部前端代码、双皮肤、10 句语音与许可证。
- 第二步用 `pkg-config` 检测 `gtk+-3.0 webkit2gtk-4.1 x11 xext xscrnsaver gio-2.0`（可选自动探测 `ayatana-appindicator3-0.1` -> `-DHAVE_APPINDICATOR`，`gtk-layer-shell-0` -> `-DHAVE_LAYER_SHELL`），调用 `cc -std=c11 -O2 -Wall -Wextra -pthread` 编译出单文件可执行程序 `build/linux/$mode/hachipet`。

### 4.2 `linux/main.c`（WebKit2GTK 容器、安全隔离与桥接协议）
1. **单实例锁与测试隔离路径**：
   - 正常模式：对 `${XDG_RUNTIME_DIR:-/tmp}/hachipet-community.lock` 加 `flock(LOCK_EX | LOCK_NB)`，已运行则静默退出 `0`。WebKit 数据目录固定为 `~/.local/share/HachiPetCommunity/profile`（缓存为 `~/.cache/HachiPetCommunity/profile`），对软链接做 `lstat` 校验。
   - `HACHIPET_TEST_MODE=1`：不抢正式单实例锁，在构建目录下创建全新一次性空目录 `manual-test-<uuid>/{agents,webkit}`。
   - `--selftest <shots_dir>`（仅 `-DSELFTEST` 启用）：使用 `webkit_website_data_manager_new_ephemeral()` 内存态存储，绝不读写用户真实目录。
2. **`pet://app/` 自定义 URI 处理器**：
   - 取可执行文件同级 `web/` 目录的 `realpath()` 作为 `web_root`。
   - 请求 `pet://app/<path>` 时，校验 `host == "app"`，拼接后对目标文件做 `realpath()`，严格断言前缀为 `web_root + "/"` 且为普通文件（防符号链接越界读取）。
   - 按后缀返回精确 MIME：`html -> text/html; charset=utf-8`、`js -> text/javascript; charset=utf-8`、`json -> application/json`、`png -> image/png`、`m4a -> audio/mp4`。
3. **导航与权限锁死**：
   - `WebKitSettings`：开启 WebGL 与 WebAudio，`set_media_playback_requires_user_gesture(FALSE)`（确保交互与台词无需额外手势即可发声），禁用开发者工具（普通版）与默认右键菜单。
   - `decide-policy` 信号：仅允许主框架加载 `pet://app/index.html`，其余导航与新窗口一律 `webkit_policy_decision_ignore()`。
   - `permission-request` 信号：一律 `webkit_permission_request_deny()`。
4. **双向通信（严格对齐 `BRIDGE.md`）**：
   - 页面 -> 外壳（`script-message-received::pet`，校验来源 URI 为 `pet://app/index.html`）：
     - `ready`：启动 2 秒定时器与光标按需轮询（`SELFTEST` 下启动自测状态机）。
     - `hit`：解析 `rects: [[x,y,w,h], ...]` 更新窗口输入穿透区域。
     - `want`：更新 `want_pointer` 与 `every_ms = max(16, every)`。
     - `state`：缓存 `muted, toy, asleep, grow, follow, skin, size` 用于同步菜单勾选状态。
     - `menu`：在当前鼠标位置弹出 `GtkMenu`。
   - 外壳 -> 页面（`webkit_web_view_evaluate_javascript`）：
     - `PET.agents(json_list)`、`PET.stopAgents()`、`PET.user(idle_sec, watching)`、`PET.pointer(x, y)`、`PET.setSize(v)`、`PET.home()`、`PET.skin('anime'|'tang')`、`PET.grow('none'|'little'|'free')`、`PET.toy(bool)`、`PET.mute(bool)`、`PET.demo()`。

### 4.3 `linux/window.c`（透明覆盖窗、多屏与全屏避让）
- **多显示器与选屏记忆**：
  - 读取 `~/.config/HachiPetCommunity/screen.conf` 中保存的显示器 connector 名称（如 `DP-1`、`HDMI-1`）；拔掉时回退主屏，插回自动恢复。
  - 监听 `GdkDisplay` 的 `monitor-added` / `monitor-removed` 及 `GdkScreen` 的 `size-changed` / `monitors-changed` 信号，同时在每 2 秒 `refresh()` 中兜底检查 `gdk_monitor_get_workarea()` 是否变化（如 Ubuntu Dock 隐藏/展开）。
- **动态点击穿透（`update_input_shape`）**：
  - 将 `rects`（CSS 像素）组合成 `cairo_region_t`（注意 GTK3 的 `gdk_window_input_shape_combine_region` 使用窗口逻辑坐标，与 CSS 像素 1:1 对应，需在 HiDPI 200% 缩放下实测核对 `gdk_window_get_scale_factor`）。
  - 鼠标左键按住拖拽期间（`button_down == true`）暂不收缩穿透区，松手后再应用最新 `rects`（与 `mac/main.swift` 的 `if down { return }` 一致，防止快速拎猫脱手）。
- **全屏应用自动避让**：
  - X11 / XWayland 下每 2 秒检查根窗口 `_NET_ACTIVE_WINDOW` 对应的窗口是否带有 `_NET_WM_STATE_FULLSCREEN` 且位于当前选定显示器上；连续两次检测到全屏则 `gtk_widget_hide()`，退出全屏后（若非用户手动「躲起来」）自动恢复显示。

### 4.4 `linux/menu.c`（托盘与右键菜单）
- 共用同一份 `GtkMenu`，菜单项与文案严格对齐 `mac/menu.swift` 与 `win/Pet.cs`：
  - `拿出逗猫棒` / `收起逗猫棒`
  - `快进看她变长`
  - `---`
  - `本次观察 Agent…` / `停止观察 Agent`（勾选态）
  - `不变长` / `一点点（你走开才长）` / `随便长`（单选勾选态）
  - `---`
  - `原版` / `糖猫玩偶`（单选勾选态）
  - `出声`（勾选态）
  - `---`
  - `小只` / `刚好` / `大只`（单选勾选态）
  - `---`
  - `叫她回来`
  - `换到另一块屏幕`（仅当 `gdk_display_get_n_monitors() >= 2` 时显示）
  - `躲起来 / 出来`
  - `退出`
- **Ubuntu 顶栏托盘**：Ubuntu 默认预装启用了 `ubuntu-appindicators`，使用 `AppIndicator` 加载打包目录中的 `web/art/anime/sit.png`（缩放为 32×32 临时/内存图标或主题图标）挂载 `GtkMenu`。
- **每次启动观察授权弹窗**：点击「本次观察 Agent…」弹出 `GtkMessageDialog`（默认焦点在「取消」按钮），明确告知仅在内存读取 `~/.claude/projects` 与 `~/.codex/sessions` 近期 JSONL、检查键鼠空闲与系统睡眠抑制、绝不上传或另存，用户点击「仅本次允许」才实例化 `AgentWatch`。绝不持久化该授权状态。

### 4.5 `linux/presence.c`（键鼠空闲时长与看视频检测）
仅当 `AgentWatch` 处于开启状态时工作（关闭观察后立即发 `PET.user(0, false)` 并停止查询）：
1. **键鼠空闲秒数（`idle_seconds`，约每 400ms 检查一次，变化显著或人刚回来 <0.4s 内立即通知页面）**：
   - 首选（原生支持 Ubuntu GNOME Wayland 与 Xorg）：通过 `GDBusConnection` 调用会话总线 `org.gnome.Mutter.IdleMonitor`（路径 `/org/gnome/Mutter/IdleMonitor/Core`，接口 `org.gnome.Mutter.IdleMonitor`，方法 `GetIdletime` -> 返回 `uint64` 毫秒）。
   - 次选：`org.freedesktop.ScreenSaver` 的 `GetSessionIdleTime`。
   - 兜底（纯 X11）：`XScreenSaverQueryInfo()`。
2. **是否在看视频/演示（`watching`，每 2 秒随 Agent 刷新检查一次）**：
   - 通过 `GDBus` 查询 `org.gnome.SessionManager`（路径 `/org/gnome/SessionManager`，方法 `IsInhibited(uint32 flags = 8)`，其中 `8` 代表 `GSM_INHIBITOR_FLAG_IDLE` 阻止屏幕空闲熄屏；若需要更细粒度防止 IDE 误判，可遍历 `GetInhibitors()` 读取各 Inhibitor 的 `GetReason()` / `GetAppId()`，匹配浏览器/播放器或含 `video` / `playback` / `playing` / `presentation` 字样的理由，逻辑与 `mac/presence.swift` 对齐）。查询失败时安全回退 `false`。

### 4.6 `linux/agents.c`（Claude Code 与 Codex 会话增量解析器）
必须 100% 对齐 `mac/agents.swift`、`win/Agents.cs` 与 `BRIDGE.md` 的行为和隐私红线：
1. **路径安全守卫（`safe_inside_home`）**：
   - 从 `$HOME`（或测试注入目录）逐级 `lstat()` 检查至目标文件，任何一级含有 `S_ISLNK`（符号链接）或越出根目录立即拒绝读取。
2. **文件监听与兜底扫描**：
   - 使用 Linux 原生 `inotify_init1(IN_NONBLOCK | IN_CLOEXEC)` 监听 `~/.claude/projects` 及其一层项目子目录、`~/.codex/sessions/YYYY/MM/DD`（今昨两天本地日期目录），通过 `g_unix_fd_add()` 接入 GLib 事件循环将变动 `.jsonl` 加入 `dirty` 集合。
   - 每 60 秒执行一次全量目录 `sweep` 兜底（处理跨天新建的日期目录或刚创建的项目目录）。
   - 后台单工作线程串行执行 `scan()`（约每 2 秒调度一次，若上一轮未跑完则跳过，停止观察时丢弃在途结果）。
3. **增量尾部读取与过期规则**：
   - 会话静默超时：`quiet = 11 * 60` 秒（Claude `subagents/*.jsonl` 的修改时间可刷新对应父会话 `<session>.jsonl` 的 `alive` 时间，但不解析子代理正文）。
   - 首次读取大文件按 `256 KB -> 4 MB -> 64 MB` 三档从文件末尾回溯查找最近一轮状态与起点，丢弃开头半行；后续仅在文件变长且上一断点前一个字节仍为 `\n`（`0x0A`）时做增量追加读取，末尾未换行的半行留待下次读取。
   - 未知格式兜底：若累计读满 `>= 20` 行却未识别出任何已知标记，则以 `now - mtime < 90s` 估算 `working`。
4. **JSONL 行级状态判定（无需把几 MB 的图片/工具输出完整反序列化）**：
   - **Codex**：
     - 快速通道：检查行首前 300 字节，若包含 `"type":"response_item"`，直接判定 `(working=true, begins=false)` 并从行首提取 `"timestamp":"..."`（避开几 MB 的截图行）。
     - 事件行：解析 `type == "event_msg"` 的 `payload.type`：
       - `"task_started"` / `"turn_started"` -> `(working=true, begins=true, timestamp)`
       - `"task_complete"` / `"turn_complete"` / `"turn_aborted"` -> `(working=false, begins=false, timestamp)`
   - **Claude Code**：
     - 忽略 `isSidechain == true` 或 `isMeta == true` 或无 `message` 对象的行。
     - `type == "assistant"`：若 `message.stop_reason` 属于 `{"end_turn", "stop_sequence", "max_tokens", "refusal"}` -> `working=false`，否则 `working=true`（`begins=false`）。
     - `type == "user"`：
       - 若 `message.content` 为数组且含 `{"type":"tool_result"}` -> `(working=true, begins=false)`；
       - 取首个文本块（或字符串 `content`）的前 25 个字符检查前缀：
         - 以 `"[Request interrupted"` 开头 -> `(working=false, begins=false)`；
         - 以 `"<local-command"` 或 `"<command-name>"` 开头 -> 忽略（返回 `NULL`）；
         - 其他普通用户消息 -> `(working=true, begins=true)`。
   - 计时起点规则：仅当 `working == true` 且此前 `tail.working == false`（或首次 `tail.working == unset && begins == true`）时更新 `tail.start = timestamp`，途中继续对话/工具回调不重置计时。
5. **零泄漏输出**：
   - 仅在内存中维护 `real_key -> random_uuid_v4` 映射表（会话过期或点击「停止观察 Agent」时立刻清空），只向 WebKit 传递 `[{"id":"<uuid>","who":"Claude Code"|"Codex","start":1700000000.0,"working":true}]`。

---

## 5. 分阶段实施与验收里程碑（Milestones）

在 Ubuntu 机器上按以下 5 个阶段逐步推进，每步都可独立编译验证：

- **M1 · 构建骨架与透明窗口跑通（最小可见版本）**
  - 完成 `linux/build.sh`、`linux/hachipet.h`、`linux/main.c`、`linux/window.c`。
  - 通过 `tools/stage.py` 打包资源，注册 `pet://app/`，在 Ubuntu 桌面上显示无边框透明背景的哈基米，WebGL 2 正常渲染坐姿与呼吸动画。
- **M2 · 点击穿透、拎起拉伸、右键菜单与托盘**
  - 接通 `hit` -> `gdk_window_input_shape_combine_region` 动态穿透（验证猫身外双击桌面图标/点击底层终端无阻挡，猫身上可点击、往上拎变长、右键弹菜单）。
  - 完成 `linux/menu.c`（`GtkMenu` + `AppIndicator` 顶栏托盘），验证双皮肤切换（原版 / 糖猫玩偶）、缩放（0.75 / 1 / 1.4）、快进看她变长（`demo`）、逗猫棒（`toy`）与 10 句 `.m4a` 语音发声。
- **M3 · 键鼠空闲、全屏避让与多屏切换**
  - 完成 `linux/presence.c`（GDBus `Mutter.IdleMonitor` + `SessionManager` 抑制检测 + X11 兜底）以及多显示器切换与全屏自动隐藏。
- **M4 · Agent 观察器与隐私边界自测**
  - 完成 `linux/agents.c`（`inotify` + Claude Code / Codex 增量 JSONL 解析 + 软链接防护 + 随机 UUID 映射）与单次授权弹窗。
  - 先用合成 JSONL 数据运行单元测试（对标 `tools/test_agents.swift`），同时跑一遍前端 Node 自测（若有 Node 22：`node tools/test_body.mjs`、`test_grow.mjs`、`test_brain.mjs`）。
- **M5 · 图形自动化自测（`--selftest`）与文档收尾**
  - 完成 `linux/selftest.c`（`sh linux/build.sh --test && build/linux/test/hachipet --selftest build/linux/checks`），自动检验透明像素、两套皮肤切换、工作态下拖收起、合成日志驱动变长及 `PET.sound.loaded == 10` 语音解码。
  - 补充 `linux/README.md` 记录实测通过的 Ubuntu 版本、合成器（GNOME Wayland / Xorg）、DPI 缩放比例与清理目录说明（`~/.local/share/HachiPetCommunity`、`~/.cache/HachiPetCommunity`、`~/.config/HachiPetCommunity`）。

---

## 6. 不可破坏的红线检查表（Checklist）

- [ ] **不改动 `web/` 与上游文件**，保持与 `Hajimi0721owo/HachiPet` 随时无冲突 `rebase`。
- [ ] **默认关闭 Agent 观察**，每次启动必须由用户点击菜单并在确认弹窗中点「仅本次允许」后才启动 `inotify` 和日志读取，绝不把同意状态写入磁盘。
- [ ] **零隐私泄漏**：页面、控制台输出与任何自测日志中绝不能出现真实文件路径、会话文件名或用户对话文本。
- [ ] **零网络请求**：`linux/build.sh` 不得联网下载依赖，运行时 WebKit 严格拦截一切非 `pet://app/` 请求。
- [ ] **保留完整许可与署名**：打包输出目录保留 `LICENSE`、`ARTWORK_LICENSE.md`、`LICENSES/CC-BY-NC-SA-4.0.txt`、`VOICE_LICENSE.md`、`NOTICE.md` 及 `@ZipZipPipe`、`@上善无形` 署名。
