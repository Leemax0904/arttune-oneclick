# ArtTune One-Click · 0.2.3

Windows 10 2004+ / Windows 11 x64 的中文音频调优管理器，使用 .NET 8、WPF、WPF-UI、NAudio。随包内置 ArtTuneDB `2026.11-MW4`、驱动、空间插件、HRIR、LEQ 和必要工具。

ArtTune 原作者为 YouTube 的 [ArtIsWar](https://youtube.com/artiswar)，上游项目为 [ArtTuneDB](https://github.com/ArtIsWar/ArtTuneDB)。本版本由 **leegro 二次封装开发**，提供中文界面、自动耳机 EQ 与一键配置管理。第三方组件保留各自的作者与许可证。

换电脑或换 Agent 继续开发：先阅读 [AGENTS.md](AGENTS.md) 和 [开发交接文档](docs/AGENT_HANDOFF.md)。

## 0.2.3：扩充多源 IEC 711 耳机库、本地离线测量与部署修复

- **修复全新 VB-CABLE 端点缺少 `FxProperties` 导致第 5 步失败**：仅在已识别的 `Art Tune` / `Art Tune +` 端点确实缺少 `FxProperties` 时按需创建该子项；若已存在则保持纯最小权限 `QueryValues` / `SetValue` 访问，不触碰 `Render` 父目录权限。
- **一键部署鲁棒性加固与包体瘦身**：
  - `InstallCable` 仅在 VB-CABLE 安装返回成功码后才标记组件归属；注册开机续跑任务失败时降级记录日志，不再吞掉重启引导弹窗。
  - 复用已有自定义路径 Equalizer APO 时，仍确保检查 VC++ 运行库并写入 `DisableProtectedAudioDG = 1`（保留原值备份）。
  - 合并 `ProfileSwitcher` 内的 LEQ 子链与 Windows 原生侦听音频服务重启为最多一次，并在重启后等待虚拟声卡端点就绪，降低部署末尾瞬态失败与体检误报。
  - 默认移除未调用的 ~201 MiB `LEQControlPanel.exe` 载荷（LEQ 已由 C# + 内置 `LEQ-Engine.ps1` 原生管理，构建期可选 `-IncludeLeqGui`），`fetch-payloads.ps1 -Pinned` 对微软浮动 `vc_redist.x64.exe` 增加 Microsoft Authenticode 签名回退校验；启动时内置转发失败不再阻断健康体检。

- **调音库内置 `measurements/` 接入一键 AutoEQ（纯离线）**：自动扫描 ArtTuneDB 调音库自带的 `measurements/` 目录（含单文件与左右声道成对测量），直接出现在“耳机专属 EQ”列表中并优先排序，无需联网即可一键生成匹配当前目标曲线的 EQ。
- **扩充同耦合器（IEC 711）Squig.link 入耳式数据库**：在原有 GadgetryTech 头戴式/入耳式库的基础上，新增 Super* Review、HBB、TimmyV 三套同为 IEC 711 耦合器的入耳式测量源（单源超时自动跳过不阻断），并扩充国内常见 HiFi 耳机品牌中文搜索别名；CI 构建阶段自动刷新合并目录并打入安装包。

## 0.2.2：默认 Windows 原生侦听、兼容自定义 Equalizer APO 与部署加固

- **声音转发改为清晰 3 选 1，默认“Windows 原生侦听（退出软件仍有效，0 后台进程）”**：应用预设后直接关闭软件即可保持游戏出声，开关软件不再反复重启音频服务；需要更低延迟、聆听音量滑块和快捷键静音时可随时切到“内置低延迟转发”；Voicemeeter / Wave Link 用户选择“外部混音器”模式，全程不启内置转发也不改原生侦听。
- **自动兼容用户已安装的自定义路径 Equalizer APO**：若系统已将 Equalizer APO 安装在自定义路径（如 `D:\EqualizerAPO`）且 `EqualizerAPO.dll` 存在，自动复用其现有目录，不再卡在第一步也不删除用户原有配置；若仅残留失效注册表项（DLL 不存在），则自动忽略并按标准路径部署。
- **一键部署鲁棒性加固**：`RestartAudio()` 等待 `Audiosrv` 真正进入 `Running` 状态（最长 15 秒）；声道切换格式校验改为最多 6×300 ms 轮询重试；重启续装 VB-CABLE 时等待最多 10 秒让虚拟声卡端点完成枚举，减少慢速设备或刚开机时的误报失败。

## 0.2.1：退出保持出声、声道检测提示与双源更新

- **可选“彻底退出后改用 Windows 原生侦听保持出声”**：在“设置与关于 → 日常使用”新增开关。开启后，软件保持打开或最小化到托盘时仍使用内置低延迟转发；真正彻底退出软件时自动停止内置转发，并以最小权限将 `Art Tune Unified Output` 的 Windows 原生“侦听此设备”指向所选物理耳机（后台 0 自研进程，延迟略高于内置转发）。下次打开软件或切换预设时自动关闭原生侦听，防止重音；卸载时随受管 `Properties` 白名单一并恢复清理。
- **耳机声道工作模式检测与提示**：选择耳机后自动检测当前声道数，非双声道时明确提示当前工作模式（如 5.1 / 7.1 环绕或单声道），并引导在耳机驱动中关闭虚拟 7.1／空间音效、切回双声道（立体声）。
- **新增 R2 永久最新完整包同步**：GitHub Actions 在打 `v*` tag 发布时，同步将完整离线安装包上传至 Cloudflare R2 的 `latest/ArtTuneOneClick_AllInOne_Setup.exe` 固定路径，方便国内用户免梯子直接下载最新版。

## 0.2.0：多源自动更新、轻量更新包与音频链路加固

- **多源在线自动更新与轻量更新包**：`AppUpdateService` 与 `channel.json` / `latest.json` 支持多更新源与多镜像下载地址顺序回退（国内优先 Cloudflare R2，超时或失败自动回退 GitHub Releases），并校验大小、PE (`MZ`) 头与 SHA256。新增不含 200 MB `payloads\` 载荷的 `ArtTuneOneClick_AppUpdate_Setup.exe` 轻量在线更新包，保留用户已有驱动、设置与个人 EQ。
- **新手测试音兼容多声道与非 48 kHz 耳机**：`TestTone` 改为读取设备真实 `MixFormat`，经由 `StereoOutputAdapter` + `SharedOutputWaveProvider` 播放，与正式转发引擎保持一致。
- **转发引擎并发与事件降噪**：`WasapiRelayEngine` 增加重连锁保护与 `CancellationTokenSource` 释放，显式解绑停止事件防止自触发重连，并过滤无关 `PropertyKey` 通知；`MainViewModel` 仅在设备 ID 实际变化且非 `IsBusy` 时落盘状态。
- **部署与卸载健壮性**：卸载 VB-CABLE 改为仅校验 `vbcable` 单个载荷，不再强依赖其他离线组件；安装与卸载后自动清理 `staging\` 临时目录；切换 16 声道或旁路预设时跳过对 `Cable16` 写入多余的 LEQ 注册表项；`HeSuViController` 支持带引号参数解析；`AutoEqOptimizer` 预计算滤波器系数与余弦表加速生成；`GitHubReleaseService` 复用共享 `HttpClient`。

## 0.1.9：注册表兼容、多声道耳机与程序更新

- 移除应用集成层对 MMDevices / Render 整树的 PowerShell 枚举。设备备份、名称、APO 槽位和 LEQ 使用已识别端点的具体路径，只申请 QueryValues / SetValue；无需给整个 Render 目录增加权限。新备份只记录本程序管理的属性，使用 UTF-16 .reg 格式，旧版完整备份继续可读。
- 内置转发支持常规 1～32 声道共享输出：单声道合并左右，双声道保持原样，多声道只播放前置左右，其余静音。保留设备的 WAVEFORMATEXTENSIBLE 扬声器布局，不自动更改用户耳机 / DAC 的 Windows 声道配置。已经由 ArtTune 处理好的双耳声音仍来自 Unified Output。
- 切换前只读检查输出格式；失败后的恢复逐项执行，单个失败不阻断其他恢复项。错误同时显示原始原因和没有恢复成功的项目。
- “导出设备报告”同时附带具体端点的注册表值访问检查及管理员状态，检查只打开句柄，不写值、不改权限。真正拒绝写值或缺少必要音频服务的精简系统仍可能无法部署，应根据诊断报告定位。
- “设置与关于”新增独立的程序更新：启动后检查、发现版本提示、下载进度和取消、大小及 SHA256 校验、安装前确认、覆盖升级后重新打开。支持 HTTPS 更新源和安装包；下载失败不会应用未验证的文件。程序更新不会自动重新部署音频组件，也不会强制重启 Windows。

## 0.1.8：安装入口、重启提示与撤销修复

- 首页始终显示“安装与配置”入口：首次显示“一键安装并配置”，中断后显示“继续安装”，已部署显示“重新配置”。可展开查看全部九步及已完成进度。
- 安装需要重启时弹出提示，并在各页面顶部持续显示等待重启横幅；提供主动确认后的重启按钮和手动接续入口。程序不会自行重启电脑。保留原来的登录自动接续逻辑。
- 等待重启或撤销中断时，不允许从界面应用调音或生成 EQ。安装前也会引导先完成音频部署。
- 修复撤销时删除整个 MMDevices FxProperties 子树引发的注册表拒绝访问：解析原始 .reg 备份，只恢复本程序管理过的音效槽位、LEQ、设备名称与相关属性。只申请 QueryValues / SetValue 权限，保留 Windows 与厂商的其他值、子项和权限。
- 恢复前检查全部目标键的写入权限，检测并发变化；后续写入失败时回滚本批已写入的值。恢复后逐值校验，失败信息包含具体设备与注册表路径。
- 撤销中断时持久保留未完成标志、备份与部署记录，下次启动不自动恢复游戏转发，并显示重试撤销／重新配置入口。全部恢复、服务重启和清理成功后才提交撤销完成，随后提示用户重启 Windows。

## 0.1.7：简化界面与作者署名

- 首页集中为输出设备、调音预设、聆听音量。部署完成后隐藏首次配置提示，默认窗口中直接显示“应用调音”。设备排查、旧风格、枪声 / 头模和高级增益均可展开使用。
- 统一深色面板、薄荷绿强调色、线条导航图标、按钮、圆角及间距；明确主要按钮与辅助入口，补充键盘焦点及可访问名称。
- 自动 EQ 保留型号搜索、模式确认、生成应用与按版本匹配。手动导入、版本管理和型号列表更新保留在展开项中。
- 在侧栏持续展示 ArtIsWar（YouTube）及 leegro；“设置与关于”提供完整署名、原作者频道与上游 GitHub 链接。安装程序发布者与主程序公司信息为 leegro。

## 0.1.6：自动生成耳机 EQ 与按版本显示游戏指南

完成音频部署后，在“耳机专属 EQ”搜索品牌 / 型号，确认连接模式、降噪状态和耳罩版本，点击“生成并应用耳机 EQ”。不需要打开网站、上传 Target 或手动导入结果。

- 内置 618 个 GadgetryTech 测量版本（入耳式 177、头戴式 441），支持中文品牌别名搜索。型号列表可联网更新；缺少对应型号时可先用默认调音，不会猜测相似耳机。
- 原始左右声道测量仅在首次选择该型号时下载到本地，后续可离线使用。已确认缺失的单侧测量也会缓存状态，单侧来源不需要每次联网。
- 生成时使用当前游戏 / 调音版本的本地 Target。启用自动模式后，每次应用预设（含收藏预设）都会为当前耳机匹配相应版本 EQ，已生成且未被修改的结果直接复用。
- 运算在本机完成，无需额外安装 Python 或浏览器插件。使用 48 kHz 的 RBJ 峰值滤波器，最多 10 段，拟合范围 20～7500 Hz，带平滑、单段增益 / Q 限制及输出预衰减。

游戏指南按当前游戏与调音版本生成：MW4 V1 使用 Art Tune + / Windows Default；BO7 的 8 声道版本使用 Art Tune / 7.1；BO7 V5 保持 Art Tune + / Windows Default。

## 0.1.5：耳机与播放设备识别

- 耳机列表补充声卡名称，3.5mm 耳机可能显示为“扬声器（Realtek Audio）”，不必出现耳机型号。用户自定义名称中的 Virtual / Voicemeeter 等字样不再导致物理声卡被隐藏。
- 新增“显示其他播放设备”，允许选择厂商虚拟音效或混音器输出；Art Tune 自身的虚拟声卡和录音设备始终不能用作聆听输出，避免直接回送。
- 逐个读取端点，单个失效设备不会中断整份列表；插拔或启用设备后自动刷新；提供 Windows 声音设置入口和本地设备报告导出。

## 0.1.4：应用图标

新增原创薄荷绿耳机 / 波形图标，统一用于主 EXE、窗口、任务栏、系统托盘、安装程序和快捷方式。ICO 包含 16、20、24、32、40、48、64、128、256 像素版本。SVG 源文件与 `scripts/generate-icons.ps1` 随源码提供，可在 Windows 上重新生成。

## 发布哪些文件

- **首次安装（完整离线包）**：`ArtTuneOneClick_AllInOne_Setup.exe`，包含主程序、.NET 运行时与全部离线驱动/插件载荷，适合新用户或首次部署。
- **在线自动更新（轻量包）**：`ArtTuneOneClick_AppUpdate_Setup.exe` + `latest.json`，仅更新主程序本体，供已安装用户通过软件内置更新升级。
- **免安装使用**：`ArtTuneOneClick-Portable.zip`，用户须完整解压，保持 `payloads/`、`Resources/` 与主程序的目录结构。
- `dist/app/ArtTuneOneClick.exe` 是主程序，缺少随包组件时无法完成部署与修复，不适合单独发布。

## 0.1.3：响度均衡、旁路与最终音量

- V3 按版本说明启用 Windows 响度均衡，释放时间为 2；BO7 V4 与 16 声道版本不启用。自动开关关闭或进入原声旁路时，响度均衡关闭。
- 将 Windows 响度均衡接入 E-APO 子链（`PreMixChild` / `PostMixChild`），保留 E-APO 的 LFX/GFX 挂载；体检同时检查开关、释放时间与子链。
- 新增 0～100% 聆听音量与 −60～+12 dB 高级调音链增益，修复旁路启动 HeSuVi 后又自动插入环绕 Include 的问题。

## 0.1.2：版本 EQ 管理与完整中文指南

- 每个“游戏 / 调音版本”分别记住最后成功应用的 EQ；新导入 EQ 记录所选版本的目标曲线指纹，相同目标允许一键复制复用。
- COD 与 BF6 完整中文指南内置到程序，保留英文选项原名；设置页解释内置转发与 Voicemeeter 路由，并提供将系统默认播放改为所选耳机的快捷按钮。

## 三种声音路由

**默认：Windows 原生侦听（退出软件仍有效，0 后台进程）。** 游戏选择 Art Tune / Art Tune +，音效处理后由 Windows 原生将 Unified Output 侦听转发至所选物理耳机，应用预设后可直接关闭本程序。

**内置低延迟转发（不安装 Voicemeeter）：** 在设置中切换为“内置低延迟转发”并保存，由本程序以 WASAPI 共享模式转发至所选物理耳机，支持 0～100% 聆听音量与快捷键静音；可选勾选“彻底退出后改用 Windows 原生侦听保持出声”。

**搭配已有 Voicemeeter / Wave Link：** 在设置中选择“外部混音器”模式并保存；Voicemeeter 的一个硬件输入选择 WDM: Art Tune Unified Output，打开该输入的 A1；A1 选择物理耳机。系统默认播放选择 Voicemeeter Input，其虚拟输入也打开 A1。游戏仍输出到 Art Tune / Art Tune +。

## 使用

1. 安装 `ArtTuneOneClick_AllInOne_Setup.exe`，或解压整个便携 ZIP；保持 `payloads/` 与主程序同级。
2. 启动程序并接受 Windows 管理员提示。选择物理耳机，播放低音量测试音，再点击「一键安装并配置」。
3. 首次安装 VB-CABLE 需要重启；程序保存进度，并注册登录后续跑任务。重启后选择游戏和预设，点击应用。
4. 游戏的输出设备选择对应的 `Art Tune` / `Art Tune +`。具体设置见程序中的「游戏设置指南」。

快捷键：`Ctrl+Alt+B` 对比原声，`Ctrl+Alt+M` 静音，`Ctrl+Alt+P` 切换下一个收藏预设。

## 验证范围与当前限制

- 本项目仅在 Windows 音频层（Core Audio / WASAPI + Equalizer APO + VB-CABLE）处理音频流，不读取或修改游戏进程内存与文件；具体反作弊兼容性请以各游戏官方规则为准。如对后台常驻程序有顾虑，可使用“外部混音器模式”或“彻底退出后改用 Windows 原生侦听”并在游戏前退出主程序。
- 驱动安装、受保护注册表写入、重启续跑、在线覆盖更新和退出交棒原生侦听需要在实机 Windows 10/11 x64 环境最终验收。
- WASAPI 请求 10 ms 播放缓冲，实际总延迟受驱动、采样率和设备影响；Windows 原生侦听模式延迟通常高于内置转发（约 30～60 ms）。
- 程序卸载器只移除管理器本体。请先在程序设置中「卸载音频组件」恢复音频部署，再卸载本体。个人数据与备份保留在 `%LocalAppData%\ArtTuneOneClick`。
- 当前没有商业代码签名证书。离线载荷与在线更新均通过 SHA256 校验完整性。

## 构建

需要 .NET 8 SDK 与 Inno Setup 6。PowerShell：

```powershell
.\scripts\fetch-payloads.ps1
dotnet test ArtTuneOneClick.sln -c Release
.\scripts\build.ps1 -SkipFetch -Iscc 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' -UpdateManifestUrl 'https://…/latest.json' -FallbackUpdateManifestUrls @('https://github.com/Leemax0904/arttune-oneclick/releases/latest/download/latest.json')
```

生成：`dist/ArtTuneOneClick_AllInOne_Setup.exe`、`dist/ArtTuneOneClick_AppUpdate_Setup.exe` 与 `dist/ArtTuneOneClick-Portable.zip`。
