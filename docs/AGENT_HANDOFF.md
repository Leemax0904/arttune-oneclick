# ArtTune One-Click 调试与开发交接

更新日期：2026-12-01，Asia/Shanghai。当前版本：0.2.3。此文档用于换电脑或换 Agent 后接续，源码与测试才是实现事实；原始开发计划是历史需求资料，不代表所有里程碑已经验收。

## 项目与署名

Windows 10 2004+ / Windows 11 x64，.NET 8 WPF。WPF-UI 4.0.2、NAudio 2.2.1、CommunityToolkit.Mvvm 8.4.0、Inno Setup 6。源码 GPL-3.0，第三方载荷保留各自许可证。

ArtTune 原作者为 [ArtIsWar](https://youtube.com/artiswar)，上游 [ArtTuneDB](https://github.com/ArtIsWar/ArtTuneDB)；leegro 负责中文界面与二次封装开发。不要将本项目称为官方 ArtTuneKit。

## 在另一台电脑开始

1. 登录已获权限的 GitHub 账号，从私有仓库执行 `git clone https://github.com/Leemax0904/arttune-oneclick.git`，以 `main` 接续开发。也可以下载源码 ZIP 解压；若下载的是 Git bundle，执行 `git clone ArtTuneOneClick-0.1.9-Git.bundle ArtTuneOneClick`。源码不包含个人设置、现场日志或密钥。
2. 安装 Git、.NET 8 SDK（x64）；完整打包还需 Inno Setup 6。
3. 从项目根目录运行 `powershell -ExecutionPolicy Bypass -File scripts/fetch-payloads.ps1 -Pinned`，按跟踪的 manifest 获取并验证 12 个离线载荷。也可以把保留的原始 payloads 目录完整放回项目根目录。
4. 执行 `dotnet test ArtTuneOneClick.sln -c Release`。当前基线 195 项通过。
5. 执行 `powershell -ExecutionPolicy Bypass -File scripts/build.ps1 -SkipFetch -Iscc 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'`。构建产物在 `dist/`；安装包为 `ArtTuneOneClick_AllInOne_Setup.exe`。
6. 预览不启动音频：先 build solution，再执行 `dotnet src/ArtTuneOneClick/bin/x64/Release/net8.0-windows10.0.19041.0/ArtTuneOneClick.dll --preview --render-preview .local/preview.png --render-all`。

完整界面烟测为 `dotnet run --project tools/UiSmoke/UiSmoke.csproj -c Release`，会检查导航、安装／重启状态、更新通知、取消入口和绑定错误，截图与测试状态写入 `.local/`。测试更新使用隔离 HTTP 响应，不会下载安装程序或启动音频。

固定载荷的 URL 将来可能变更，尤其是微软运行时的浮动下载地址。`-Pinned` 校验不匹配时会停止，不应静默接受新文件；可使用保存的原始 payloads，或有意升级依赖并重新回归。没有 `-Pinned` 的获取流程会获取上游最新调音库与 LEQ，可能改变数据，应作为依赖升级处理。

## 目录与入口

| 路径 | 用途 |
|---|---|
| `src/ArtTuneOneClick/Views/MainWindow.xaml` | 五个页面、安装进度、更新提示和托盘 |
| `ViewModels/MainViewModel*.cs` | 操作编排、自动 EQ、安装／重启状态、程序更新 |
| `Core/Installer/StackInstaller.cs` | 九步安装、恢复与撤销 |
| `Core/Native/EndpointRegistryAccess.cs` | 已知设备路径的最小权限读取、写入与定点备份 |
| `Core/Native/EndpointRegistryRestore.cs` | 兼容旧 .reg 的受管属性恢复、预检与回滚 |
| `Core/Audio/LeqController.cs` | 原生 LEQ 开关、释放时间和 E-APO 子链 |
| `Core/Audio/WasapiRelayEngine.cs` | Unified Output 到耳机的共享模式转发 |
| `Core/Audio/StereoOutputAdapter.cs` | 双耳信号到 1～32 声道输出及布局掩码适配 |
| `Core/Audio/ProfileSwitcher.cs` | 8／16 声道切换及逐项恢复 |
| `Core/Library/AutoEqService.cs` | 测量缓存、按 Target 生成 EQ 与复用 |
| `Core/Updates/AppUpdateService.cs` | 程序更新信息、下载、校验和安装启动参数 |
| `Resources/Updates/channel.json` | 内置固定更新源，目前为空 |
| `tests/ArtTuneOneClick.Tests` | 自动化测试及真实载荷解析检查 |
| `scripts/new-app-update.ps1` | 为已构建的 EXE 生成版本、大小、SHA256 与下载地址 |

表中 `ViewModels/`、`Core/`、`Resources/` 均位于 `src/ArtTuneOneClick/`。

## 版本演进

- 0.1.1：保留被进程持有的调音库目录，以逐文件替换修复更新时 access denied。
- 0.1.2：每游戏／版本的 EQ 关联、目标指纹与中文指南，保留外部 Voicemeeter 路由。
- 0.1.3：将 Windows LEQ 连接为 E-APO 子链；最终游戏聆听音量为 0～100%，高级增益为 −60～+12 dB。
- 0.1.4：统一 EXE、窗口、任务栏、托盘与安装包图标。
- 0.1.5：逐端点容错、Core Audio 回退、完整声卡名、热插拔刷新及设备报告。
- 0.1.6：内置 618 条 GadgetryTech 型号／模式索引，原生 PEQ 计算与版本缓存；按游戏版本显示指南。
- 0.1.7：简化深色 UI，加入 ArtIsWar 与 leegro 署名。
- 0.1.8：常驻安装／重新配置入口、九步进度和重启横幅；撤销改为逐值恢复并保留未完成状态。
- 0.1.9：移除集成层的 Render 根目录枚举和整设备 reg export；多声道耳机不再因非双声道被直接拒绝；增加程序更新客户端和诊断权限检查。
- 0.2.0–0.2.3：多源自动更新与轻量更新包；默认 Windows 原生侦听 3 选 1 路由；兼容自定义路径 Equalizer APO；按需创建缺失的 `FxProperties`；多源 IEC 711 与本地离线 AutoEQ；合并 `Audiosrv` 重启与端点稳定等待、非致命续跑任务注册、移除未调用的 210 MB `LEQControlPanel.exe` 载荷及 `vcredist` Authenticode 签名回退校验。

## 最新反馈与边界

用户反馈很多首次部署失败，主要为 MMDevices/Audio/Render 拒绝访问，以及切换失败后再次触发“请选择工作在双声道模式的耳机或 DAC”。

已确认的代码路径：旧 LEQ 每次通过 Get-AudioDeviceInfo 枚举 Render；旧转发发现输出 MixFormat 非 1 / 2 声道就抛错。0.1.9 已移除这些限制，并以拒绝父目录枚举的隔离注册表测试和合成多声道样本验证。不能据错误摘要认定每个远端反馈者都是相同根因；真正缺少音频服务或拒绝 SetValue 的系统仍需查具体报告。

下一步优先取得一位失败用户在 0.1.9 的“导出设备报告”及最近错误日志，确认失败阶段、管理员状态、具体键权限、共享声道数和设备类型。日志与个人设备备份仅用于该次调试，避免直接提交到仓库。

尚待实机验收：干净 Windows 首次驱动安装与登录接续；全部驱动撤销；部分厂商虚拟 7.1 和蓝牙模式；实际声音处理、延迟与听感；联网更新下载后关闭／覆盖安装／重开。不要把配置检查或计算拟合误差称为实际听感验证。

## 音频规则

- 游戏：MW4 V1、BO7 V5 走 Art Tune +（16ch）和 Windows Default；BO7 V0～V4 走 Art Tune（8ch）和 7.1。
- BO7 8ch 的明确 7.1 来自用户要求；上游通用文档目前写 Windows Default 跟随端点格式，相关差异在中文指南中保留。
- 版本号是调音方案版本，不是游戏赛季。BO7 V3 按预设启用 LEQ，release 为 2；V4 与 16ch 预设不启用。
- 内置声音转发读取 Unified Output 的双声道，送到所选物理／厂商输出。多声道输出只用 FL/FR，其余静音，不改物理设备声道格式。
- 外部混音器模式不改 Voicemeeter 总线；系统声音与游戏调音是独立路径。
- 自动 EQ 不能凭声卡名猜耳机，需用户确认实际型号。索引 618 项，177 IEM、441 headset 变体。首次测量下载联网，之后缓存；目标为当前本地 Target，算法 ArtTune-PEQ-1。不要宣称参数与 Squig 网站优化器完全相同。

## 程序更新与在线状态

客户端支持 HTTPS manifest、版本比较、下载进度／取消、大小／SHA256／MZ 校验、安装前确认，安装后重新打开。更新前持久状态和个人 EQ 留在原位置，不强制重启电脑。

发布者目前没有固定公开下载地址，`channel.json` 为空。在线更新尚未对用户接通。确定地址后用 `build.ps1 -UpdateManifestUrl <HTTPS JSON 直链>` 构建，上传 EXE，并用 `new-app-update.ps1` 生成和上传同一固定位置的 latest.json。0.1.8 以前需手动升级一次带来源的版本；0.1.9 也支持手动配置发布者来源。

开发交接入口为 [GitHub 私有仓库 Leemax0904/arttune-oneclick](https://github.com/Leemax0904/arttune-oneclick)，登录有权限的账号后访问。`main` 包含最新交接文档，`v0.1.9` 保留已测试应用的版本基线。安装包、原始离线载荷、源码 ZIP 与 Git bundle 放在该仓库的 [0.1.9 Release 附件](https://github.com/Leemax0904/arttune-oneclick/releases/tag/v0.1.9)，不要将大二进制提交到 Git。离线载荷 ZIP 解压到项目根目录，会生成 `payloads/`；按 manifest 验证后可跳过重新下载。

GitHub 仓库及附件均为私有，不能作为普通用户无需登录的程序更新源，`channel.json` 仍为空。此前 ChatGPT 私有交接页用户打开显示“Page unavailable”，不再作为交接入口。源码 ZIP 与 Git bundle 同时保留本机副本；不要从文件、聊天或历史中提取密钥并提交。

## 状态与敏感数据

默认现场位置为 Program Files/EqualizerAPO/config 和 LocalAppData/ArtTuneOneClick。开发验证显式传入独立 AppPaths，或使用 --preview。安装检查点、RebootPending、UninstallPending、个人 EQ 元数据与备份需保持兼容。当前机器的日志、配置、设备备份和私钥不在源码／Git bundle 中。

## 给下一位 Agent 的起始任务

先阅读本文件及 AGENTS.md，确认代码版本和 `dotnet test` 基线。按用户新的反馈选择调试项；先分析报告与复现条件，再改代码。完成后更新 QA 记录、源码版本和安装包版本，给用户一个明确的最终安装 EXE。需要接通 GitHub 或公共更新源时，使用用户已有效授权的账号，不要声称尚未上传的内容已上线。
