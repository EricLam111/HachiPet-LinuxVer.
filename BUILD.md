# 从源码构建

在项目根目录运行命令。源码已包含原版和糖猫玩偶的 23 张 PNG、2 份 art.json 及 10 个成品语音文件，不需要另取素材。构建使用 Python 3.9 以上的标准库，不发起下载。

## macOS

需要 Swift 编译器、macOS SDK 和命令行工具。默认构建本机架构，部署目标为 macOS 13.0。本次用 Apple 芯片与 Swift 6.3.2 验证。

```sh
sh mac/build.sh
open "build/app/哈基米桌宠.app"
```

第一行生成带本地临时签名的完整应用，第二行启动它。项目许可附在应用的 Contents/Resources 目录。若已有同名应用，构建会停止。重新构建前，请先退出对应版本并将旧应用移到别处。

## Windows x64 预览

需要 .NET Framework 4.8 的 64 位框架编译器、可执行的 `python` 3.9+ 和 Microsoft Edge WebView2 Runtime。运行时和构建用 SDK 是两个独立组件。

先准备 [Microsoft.Web.WebView2 1.0.3650.58](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3650.58) 的原始 nupkg，放在 `win\obj\webview2.nupkg`。构建会核验 SHA-256，预期值为 `911a472128c82ac8baa0c486c23342cc9dd6e7dc50d754e676726642ca065c60`。脚本仅从中提取两份 DLL 与两份声明。

在命令提示符中执行以下两行。

```bat
win\build.cmd
win\build\app\HachiPet.exe
```

请一起保留 exe、DLL、web 和声明文件。若已有 win\build\app 目录，请先移走旧构建。WebView2 数据目录被系统策略或环境变量改写时，程序会停止启动，避免误用其他配置。

## 资源与许可

`tools/stage.py` 按白名单复制网页、两套完整皮肤、十句成品语音和许可文件。脚本按 art.json 校验姿势清单，缺少任何一张都会报错。原版有 sit_blink，糖猫不眨眼。长条贴图的 cut1 和 cut2 之间应留直筒，分别用于拉伸或重复采样。

源码中的 [MIT](LICENSE)、[美术声明](ARTWORK_LICENSE.md)、[完整 CC 条款](LICENSES/CC-BY-NC-SA-4.0.txt)、[语音许可](VOICE_LICENSE.md)和[组件说明](NOTICE.md)会随两端构建一起输出。Windows 另有 SDK 声明。

## 自测

有 Node.js 22 时，可逐项执行以下命令，无 npm 依赖。行为测试模拟声音调用。

```sh
node tools/test_body.mjs
node tools/test_grow.mjs
node tools/test_brain.mjs
```

Mac 解析器测试在 build 里创建合成日志。图形自测使用独立测试应用、透明窗口和一次性网页存储，自动静音，只向自身窗口发送模拟事件并截取自身画面。测试包括两套皮肤下拖收起、切换和语音解码。

```sh
sh tools/test_agents.sh
sh mac/build.sh --test
mkdir -p build/checks
"build/test/哈基米桌宠.app/Contents/MacOS/HachiPet" --selftest "$PWD/build/checks"
```

Windows 的图形自测会显示窗口和底板，采样测试点颜色，保存 WebView 截图与日志。仅在允许占用桌面时执行。

```bat
win\build.cmd --test
start "" /wait win\build\test\HachiPet.exe --selftest win\shots
```

Windows 手动验收可在新的命令提示符先执行 `set HACHIPET_TEST_MODE=1`，再从同一窗口打开普通版。它会使用全新空会话目录和独立 WebView2 配置，程序目录需要可写。请先确认没有其他同版实例占用单实例锁。

两端仍需另验普通启动、真实多屏、视频、全屏、实际音量、休眠恢复与长期运行。Windows 真机自测结果请与交叉编译结果分开记录。
