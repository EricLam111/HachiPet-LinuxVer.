<p align="center">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/cover.png">
  <img src="docs/cover.webp" width="100%" alt="HachiPet 哈基米桌宠 · 拎一下，长一截。松开手，又弹回一小团。陪你等 AI 干活。">
</picture>
</p>

<h3 align="center">HachiPet · 哈基米桌宠</h3>

<p align="center"><strong>拎一下，长一截。松开手，她又弹回一小团。</strong><br>等 AI 干活时，哈基米会在墙边敲电脑；你去吃个饭，她能一路长到屏幕顶，再倒挂下来。片里的月球就留在片里啦。</p>

<p align="center">
  <a href="#让-agent-帮你构建或定制"><strong>Agent 构建</strong></a> · <a href="#两种皮肤四种互动">怎么玩</a> · <a href="#陪你等-ai-干活">等 AI</a> · <a href="#获取与隐私">获取</a> · <a href="#许可与署名">许可</a>
</p>

## 两种皮肤，四种互动

**原版和糖猫玩偶都在，右键就能换。** 两套完整皮肤、10 句哈基米语音和互动音效随源码附带；首次启动无需登录，默认不观察 AI 任务。

<p align="center">
  <img src="docs/skins.webp" width="100%" alt="原版哈基米与糖猫玩偶双皮肤互动一览：坐姿、拎起变长、抱大肥鱼与逗猫棒、趴睡与屏顶倒挂">
</p>

- **拎起来变长**：按住她往上拎，越拎越长，松开手弹回一小团。
- **大肥鱼逗猫棒**：右键点她或打开菜单选「拿出逗猫棒」，把大肥鱼放低一点等她抓住。
- **一键看倒挂**：选「快进看她变长」，不用装 AI 工具、也不用开观察权限就能直接看她一路爬到屏顶倒挂下来。
- **双皮肤与出声**：右键在「原版」与「糖猫玩偶（眯眼短爪）」间随时切换；「出声」默认勾选，播放预先配好的短句（不会朗读你的聊天），随时可静音。

> 看不到她时先检查「躲起来 / 出来」；她坐着时选「叫她回来」可带回屏幕右侧，Mac 还支持切换屏幕。

## 陪你等 AI 干活

**观察默认关闭，每次启动都要重新同意。** 点菜单里的「本次观察 Agent…」，看完提示确认后，她会同时关注本机 **Claude Code** 和 **Codex** 的运行状态——只报状态，绝不替你发指令。

<p align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/watch-ai-dark.webp">
  <img src="docs/watch-ai.webp" width="100%" alt="陪你等 AI 干活：满 45 秒起身敲电脑，离开 3 分钟长到屏顶倒挂，碰键鼠立刻缩回；观察默认关闭，绝不上传会话">
</picture>
</p>

| 变长模式 | 有任务在跑时 |
| :--- | :--- |
| **一点点（默认）** | 通常满 45 秒才起身；键鼠安静约 3 分钟后放开长高；回来碰一下键鼠，长条立刻缩回去 |
| **随便长** | 一边用电脑也可以看着她一路长高 |
| **不变长** | 不再自动站起来，任务结束时仍然会探头报信 |

工作时点一下头，或按住头往下拖再松手，她会先坐下休息至少 10 分钟（并等当时那批任务结束）。任务结束也可能是被打断，请回原应用确认结果；随时点 **「停止观察 Agent」** 或退出即可停止读日志（「躲起来」和「不变长」会保留观察）。

## 让 Agent 帮你构建或定制

HachiPet 同样面向 AI Agent 设计——你可以把下面这段发给本机 Agent，让它从源码直接帮你编译安装，或者按你的喜好定制皮肤、变长节奏与新玩法。

```text
请帮我在本机从源码构建并运行 GitHub 项目
Hajimi0721owo/HachiPet

先读仓库里的 AGENTS.md 和 BUILD.md。
检查我的系统与编译依赖，告诉我需要准备什么再动手。
保留默认关闭 Agent 观察和全部本地隐私边界，
不要改动我的 AI 工具配置或上传本地文件。
构建完成后告诉我启动和退出方式。
```

## 获取与隐私

| 平台 | 运行方式 | 说明 |
| :--- | :--- | :--- |
| **Mac · Apple 芯片** | 将「哈基米桌宠.app」拷到应用程序目录后双击（无 Dock 图标，菜单栏出现猫图标或「喵」） | 目标 macOS 13+，源码构建见 [BUILD.md](BUILD.md#macos) |
| **Windows · x64 预览** | 将整包解压到同一文件夹后双击 `HachiPet.exe`（托盘图标可能收在 `∧` 里） | 需 .NET 4.8 与 WebView2 Runtime，保留同目录 DLL 与 `web`，构建见 [BUILD.md](BUILD.md#windows-x64-预览) |

两端都需要可用的 WebGL 2。如系统拦截未签名应用，请核对来源或按 [构建说明](BUILD.md) 在本机自行编译，保留系统安全设置。

<details>
<summary><strong>版本与验证状态</strong>　0.3 源码预览版实测范围</summary>

- **当前阶段**：`0.3 源码预览版`，暂未提供预编译安装包；已有源码可按 [BUILD.md](BUILD.md) 在本机生成完整应用。
- **Mac**：已在 macOS 26.3（Apple 芯片）构建并通过透明窗口自测；本地签名，未经 Apple 公证。
- **Windows x64 预览**：目前仅在 Mac 交叉编译并以模拟数据检查部分逻辑，候选版尚未在真实 Windows 上运行。

</details>

<details>
<summary><strong>隐私与数据细节</strong>　平时读什么、同意观察后读什么</summary>

- **平时**：只使用光标位置、鼠标按键状态和屏幕工作区判断点击范围（Mac 另读取窗口边界与层级以避开全屏）。不录屏、不录音、不记录键盘内容。
- **同意观察后**：仅在本机内存读取用户主目录下 `.claude/projects` 与 `.codex/sessions` 里近期的 JSONL 日志（检查文件变化、任务标记、时间、键鼠空闲时长及 Claude 中断/命令前缀）。Mac 结合进程路径与电源断言估计是否在看视频（可能误判）；Windows 只看主屏，暂未实现视频判断与自动避让全屏。
- **零上传隔离**：页面只收到临时编号、工具名、开始时间和工作状态，不另存、不上传会话，不修改 AI 工具配置，无需账号、密钥或在线模型（系统与 WebView2 自身更新由其各自管理）。日志格式变化或自定义目录可能导致漏报或误报。详见 [BRIDGE.md](BRIDGE.md)。

</details>

<details>
<summary><strong>退出与彻底清理偏好</strong>　移走缓存与拉伸纪录</summary>

从菜单选「退出」后移走应用或解压文件夹即可。如需同时清除皮肤、大小、静音、长度、拉伸纪录与缓存，可只移走对应目录（请勿删除整个 Library、WebKit 或 AI 工具会话目录）：

| 平台 | 仅清理本版本对应的偏好与缓存 |
| :--- | :--- |
| **Mac** | 访达 `⇧⌘G` 前往 `~/Library/WebKit/` 与 `~/Library/Caches/`，只移走 `local.hachipet.community.skins`；屏幕选择另存于 `~/Library/Preferences/` 同名 `.plist` |
| **Windows** | 资源管理器前往 `%LOCALAPPDATA%\HachiPetCommunity`，移走其中的 `profile`（两套皮肤共用） |

</details>

## 许可与署名

| 内容 | 许可与范围 |
| :--- | :--- |
| 自有程序与文档文字 | [MIT](LICENSE)（使用与分发时保留许可与版权声明） |
| 原版、糖猫玩偶与大肥鱼玩具 | [CC BY-NC-SA 4.0](ARTWORK_LICENSE.md)（署名、非商业性使用、相同方式共享） |
| 10 句 AI 合成成品语音 | [桌宠语音许可](VOICE_LICENSE.md)（允许创作、作品收益与免费分享；出售音色、收费合成或代配须先获书面同意） |

角色原案 **@ZipZipPipe**　·　大肥鱼原角色 **@上善无形**　·　配音由工作室使用 [HachiMic](https://github.com/Hajimi0721owo/HachiMic) 制作

---

<p align="center">
  想给自己的 AI 也配一个声音？<a href="https://github.com/Hajimi0721owo/HachiMic"><strong>试试 HachiMic（哈基麦）</strong></a>
  <br>
  <sub>本地声音复刻、逐句配音与 AI 实时语音对话工作室</sub>
</p>

<p align="center">
  <a href="BUILD.md">源码构建</a> · <a href="BRIDGE.md">桥接说明</a> · <a href="NOTICE.md">第三方声明</a> · <a href="CONTRIBUTING.md">参与改进</a>
</p>
