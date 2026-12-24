# Working with HachiPet（哈基米桌宠）

## 构建与运行

用户希望从源码编译或运行本项目时，先读 [构建说明](BUILD.md)。优先复用已下载的仓库；尚未下载时克隆到独立目录，不要覆盖用户已有项目，进入仓库根目录后再执行命令。

- **macOS（Apple 芯片，macOS 13+）**：需 Swift 与命令行工具。确认没有同名旧进程在运行、且 `build/app/哈基米桌宠.app` 未被占用后，执行 `sh mac/build.sh` 生成完整应用，再按用户意愿执行 `open "build/app/哈基米桌宠.app"`。
- **Windows x64 预览**：需 .NET Framework 4.8 64 位编译器、Python 3.9+ 和 Edge WebView2 Runtime。按 [BUILD.md](BUILD.md) 准备 `win\obj\webview2.nupkg` 并核验 SHA-256 后运行 `win\build.cmd`，保留输出目录中的 exe、DLL、`web` 和声明文件。
- **自测**：有 Node.js 22 时可运行 `node tools/test_body.mjs`、`node tools/test_grow.mjs`、`node tools/test_brain.mjs`；Mac 可运行 `sh tools/test_agents.sh` 与 `sh mac/build.sh --test`。交叉编译结果与真机图形实测须分开汇报，未真机验证的项明确标明。

## 定制与代码维护

- 两端共用 `web/`。改动原生外壳与页面通信协议时，同步核对 [BRIDGE.md](BRIDGE.md)、`mac/`、`win/` 与菜单项。
- **隐私边界（不可破坏）**：必须保留「每次启动默认关闭 Agent 观察、需用户本次同意」的行为；读日志相关改动仅用合成数据验证，严禁把路径、会话文件名或对话原文传给页面或写入日志，严禁改写用户的 AI 工具配置。
- **皮肤与素材**：新增或修改皮肤时同步维护 `web/art/<skin>/art.json` 并由 `tools/stage.py` 校验清单；长条图 `cut1..cut2` 留直筒用于拉伸或平铺；糖猫玩偶保留眯眼与短圆四肢特征。
- **许可与署名**：自有代码与文档采用 [MIT](LICENSE)，原版与糖猫皮肤及大肥鱼玩具遵循 [CC BY-NC-SA 4.0](ARTWORK_LICENSE.md)，10 句语音遵循 [VOICE_LICENSE.md](VOICE_LICENSE.md)。保留角色原案 `@ZipZipPipe` 与大肥鱼原角色 `@上善无形` 署名。不要未经许可对外推送、发布或上传用户本地文件。
