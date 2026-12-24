# 外壳与本地页面

Mac 用 WKWebView 加载 `pet://app/index.html`。Windows 把 `https://hachipet.example/` 映射到本地 web 文件夹，此域名仅作虚拟来源。两端限制主页面跳转和消息来源，页面内容安全策略限制脚本、图片和数据请求。没有 HTTP 服务、模型调用、账号登录或应用内更新器。这里描述的是本项目的代码行为，未对系统组件做网络抓包。

## 页面发给外壳

Mac 用 `webkit.messageHandlers.pet`，Windows 用 `chrome.webview.postMessage`。坐标是工作区左上角起算的 CSS 像素。

| type | 字段与用途 |
| --- | --- |
| ready | 页面加载结束。正常启动不会因此读取任何会话 |
| hit | rects 是一组 [x,y,w,h]。决定接收鼠标的范围，工作时只盖住头部 |
| want | pointer 和 every 表示是否需要持续传递光标及间隔毫秒数 |
| menu | 在光标处显示菜单 |
| state | muted、toy、asleep、grow、size、skin。follow 只表示允许自动变长，与日志读取权限无关 |

## 外壳调用页面

| PET 方法 | 用途 |
| --- | --- |
| agents(list) | 每项含 id、who、start 和 working。id 是观察期间的随机编号，who 是 Claude Code 或 Codex，start 用 Unix 秒。页面不会拿到原文件名 |
| stopAgents() | 清空任务、收工气泡队列和这一轮收起标记。原生侧同时停止调度，丢弃已在途读取的结果 |
| user(seconds, watching) | 观察期间的键鼠空闲时长及视频判断。Windows 的 watching 固定为 false |
| pointer(x,y) | 光标相对工作区的位置，可在窗口外 |
| setSize、home、skin | 0.75、1 或 1.4 倍。坐着时回到右侧。原版用 anime，糖猫玩偶用 tang |
| grow、toy、mute、demo | 长度用 none、little、free。玩具和静音用布尔值。快进使用模拟时钟 |

## 为什么要问一次权限

观察只在本次进程有效。原生侧监听文件变化，约每 2 秒检查一次，按需重扫目录。先找 Claude 项目下的直接会话文件和 Codex 今昨两天的日期目录，也处理变化通知。子任务写入可让主会话保持活跃。会话约 11 分钟没有动静会过期。未知格式累计至少 20 行时，可能根据最近 90 秒是否写入估计状态。

初读可从文件尾回看最多约 64 MB，之后主要读新增的完整行，必要时重查。两端都会读入含正文的字节。Mac 可能把整行解析为 JSON 对象。Windows 逐行解析并跳过不需要的字段。Claude 的用户消息会检查中断或命令前缀，另看工具结果类型、结束原因、时间等。Codex 主要检查事件类型、响应和时间。不会将原文传给页面或写入本项目的日志。停止时已经开始的一轮读取可能仍在收尾，之后不再派发新扫描。

Mac 另用系统电源断言、相关进程路径和键鼠空闲时长做估计。Windows 用 GetLastInputInfo。日常交互需要鼠标位置及按键状态，Mac 从系统窗口列表取边界和层级。普通模式没有屏幕抓取、剪贴板读取或键盘内容钩子。自测只使用自己构造的输入，Windows 图形自测还会检查临时测试底板上的像素。

Web 本地存储使用 skin、size、muted、grow、best，并兼容旧键 alone。没有保存观察同意状态。Mac 的选屏信息另存于偏好键 screen。
