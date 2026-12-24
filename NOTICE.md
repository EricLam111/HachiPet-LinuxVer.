# 许可和第三方组件

| 随包内容 | 适用条款 |
| --- | --- |
| 项目自有程序、构建脚本和自写文档正文 | [MIT](LICENSE)，版权署名为 Hajimi0721owo 与贡献者。许可文本、第三方材料及下列素材各自保留其适用条款 |
| `web/art/anime/` 和 `web/art/tang/` | [人物美术许可与署名](ARTWORK_LICENSE.md)及 [CC BY-NC-SA 4.0 正文](LICENSES/CC-BY-NC-SA-4.0.txt)。角色原案 @ZipZipPipe，大肥鱼原角色 @上善无形 |
| `web/voice/` 中的 10 个 M4A | [哈基米桌宠语音使用许可](VOICE_LICENSE.md)。由工作室用 HachiMic 制作，使用 AI 合成 |
| 交互音效 | 由项目自有 web/sound.js 在运行时生成。无外部采样包或背景音乐 |

Mac 使用系统 Swift、AppKit、WebKit、IOKit 等组件。Windows 使用系统 .NET Framework、Windows Forms、Win32、DirectComposition 与 WebView2 Runtime。显示文字时调用设备字体。这里没有随包提供系统运行时、字体文件、配音模型或宣传片素材。

Windows 构建使用 Microsoft.Web.WebView2 1.0.3650.58 中的 Microsoft.Web.WebView2.Core.dll 与 WebView2Loader.dll（x64）。分发包含这两个文件的版本时，请同时保留构建目录里的 WebView2-LICENSE.txt 和 WebView2-NOTICE.txt 全文。SDK 及其第三方组件保留原许可和声明。

完整包同时含代码、美术与声音。单独代码可按 MIT 使用，完整包还须遵守相应素材和第三方条款。
