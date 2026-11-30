# ArtTune One-Click Manager（小白一键音频调优部署与版本切换工具）详尽开发计划与 Agent 执行指南

> **文档用途**：本文档为可直接交付给 AI Coding Agent（如 Claude Code、Cursor、Windsurf、GitHub Copilot Workspace 等）执行的完整工程架构说明书与分阶段开发计划。Agent 需严格按照本文档的技术选型、核心机制、目录结构、验收标准与打包流程执行，最终交付可在 Windows 10/11 (x64) 上直接运行的**全量离线一体包 `.exe`**（内置全部驱动、插件与调音库，小白双击零联网即可一键完成部署）。

## 1. 背景调研与产品定位

### 1.1 上游生态现状分析

根据 [ArtIsWar/ArtTuneDB](https://github.com/ArtIsWar/ArtTuneDB) 仓库与官方 [ArtTuneKit 发布介绍](https://www.youtube.com/watch?v=Ef3b3tphABA) 及 [最新音频引擎指南](https://www.youtube.com/watch?v=EB1RYlNkXTw)，当前游戏听声辨位调音栈存在以下核心结构与痛点：

* **ArtTuneDB 的能力边界**：[ArtTuneDB](https://github.com/ArtIsWar/ArtTuneDB) 提供了免费开源的调音配置库（EQ 曲线、HeSuVi 配置、HRIR 脉冲响应、ATK JSFX 插件、ATK Spatial Engine Bravo/Charlie VST 插件）以及一个交互式 Windows PowerShell 5.1 安装脚本（`Install-ArtTune.ps1`）。但官方明确说明：**该脚本只负责下载和安装底层组件，不会自动配置声道格式、Equalizer APO 路由、Voicemeeter 路由、LEQ 状态或切换具体游戏预设**——这些全部需要用户看长达数十分钟的视频教程手动操作。

* **小白用户的核心痛点**：

  1. 依赖多（VB-CABLE、Voicemeeter、ReaPlugs、Equalizer APO、HeSuVi、LEQ Control Panel、JSFX/VST），不仅极易漏装或装错路径，还经常遇到 GitHub / SourceForge 下载慢或断流。

  2. 8 声道（`Art Tune`）与 16 声道（`Art Tune +`）链路互斥：使用 BO7 V5 或 MW4 V1 等 16 声道方案时，必须在 Windows 声音控制面板（`mmsys.cpl`）中手动禁用 `Art Tune` 设备，否则会冲突失效。

  3. 切换游戏、版本、调音风格、自枪音量（Self Gun Level）或 HRIR 头模时，需要手动编辑 `C:\Program Files\EqualizerAPO\config\config.txt`、手动点击 HeSuVi 快捷方式并调整 LEQ 释放时间。

  4. Voicemeeter 路由配置复杂，小白极易出现“没声音”“麦克风串音”或“游戏切屏炸音”。

### 1.2 产品目标（对标 ArtTuneKit，且支持全量离线打包）

打造一款**零门槛、全自动、开箱即用**的 Windows 桌面软件（暂定名 **ArtTune One-Click**），让任何不懂音频原理的新手小白：

* **离线一键部署**：所有底层驱动、软件、VST/JSFX 插件、HRIR 与当前最新调音库全部直接打包在安装包/程序载荷中。打开软件只需选择自己的物理耳机/音箱，点击一次「一键安装并配置」，断网状态下也能秒级完成静默安装、设备重命名、声道格式设定、APO 挂载与音频路由接通。

* **自由秒切版本与风格**：在图形界面或系统托盘中，像切歌一样自由切换「游戏 → 版本（含 8ch 与 16ch 自动无感切换）→ 调音风格 → 自枪音量 → HRIR 头模」，无需触碰 `config.txt`、`mmsys.cpl` 或 HeSuVi 界面。

* **内置音频中继（Relay）**：默认采用软件内置的低延迟 WASAPI 音频中继将虚拟设备转发至物理耳机，彻底告别 Voicemeeter 手动配路由（同时智能兼容已安装 Elgato Wave Link 或 Voicemeeter Banana/Potato 的进阶用户）。

* **一键自愈与干净卸载**：Windows 更新后若 APO 失效或设备异常，点一次「一键体检修复」即可恢复；支持一键彻底卸载并还原系统默认音频设置；联网时仍可选点「在线更新调音库」同步上游新版本。

## 2. 全量内置打包与离线一体分发方案（All-in-One Bundled）

本项目定位为**个人自用全量打包分发**，所有依赖均在**构建阶段**通过自动化脚本（`scripts/fetch-payloads.ps1`）一次性拉齐并直接打入最终 `.exe` 安装包内，运行时优先读取本地内置载荷（0 联网依赖、0 下载失败风险），同时保留可选的在线增量更新调音库能力：

| 内置载荷目录 (`payloads/`) | 包含组件 | 获取来源（构建期自动拉取） | 部署方式 |
| ----- | ----- | ----- | ----- |
| `payloads/vbcable/` | VB-CABLE 虚拟声卡驱动（x64） | [VB-CABLE](https://vb-audio.com/Cable/) | 本地静默安装驱动并重命名 3 个端点 |
| `payloads/eapo/` | Equalizer APO (x64) | [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) | 本地 `/S` 静默安装 + 自动挂载 APO 注册表 |
| `payloads/hesuvi/` | HeSuVi + `EAC_Default.wav` / `EAC_Refined.wav` (48k/44.1k) | [HeSuVi](https://sourceforge.net/projects/hesuvi/) & [ArtTuneDB](https://github.com/ArtIsWar/ArtTuneDB) | 本地释放至 `EqualizerAPO\config\HeSuVi\` |
| `payloads/reaplugs/` | ReaPlugs VST FX Suite (x64) | [ReaPlugs](https://www.reaper.fm/reaplugs/) | 本地 `/S` 静默安装至 `VSTPlugins\ReaPlugs\` |
| `payloads/arttunedb/` | 完整调音库（`library/`、`jsfx/`、`vst/`、`version.txt`） | [ArtIsWar/ArtTuneDB Releases](https://github.com/ArtIsWar/ArtTuneDB) | 本地释放至 `ArtTuneDB\library\`、`JS\Effects\ArtTuneKit\` 与 `VSTPlugins\ArtTuneKit\` |
| `payloads/leq/` | `LEQControlPanel.exe` | [ArtIsWar/LEQControlPanel](https://github.com/ArtIsWar/LEQControlPanel) | 本地释放并自动启用 LEQ 注册表配置 |
| `payloads/voicemeeter/`（可选） | Voicemeeter Standard | [Voicemeeter](https://vb-audio.com/Voicemeeter/) | 默认走内置 WASAPI Relay 跳过安装；仅用户手动切换传统模式时调用 |

> **打包形态**：使用 **Inno Setup** 将 `.NET 8` 自包含主程序与整个 `payloads/` 目录压缩封装为**单一离线安装包 `ArtTuneOneClick_AllInOne_Setup.exe`**（预计总体积约 80–120 MB，双击一路到底即用）；同时也支持输出免安装便携目录版（`ArtTuneOneClick.exe` + 同级 `payloads/`）。

## 3. 技术栈选型（推荐方案与架构约束）

为了确保 Agent 能稳定操控 Windows 底层音频接口（COM / 注册表 / PnP 设备 / WASAPI）并直接产出轻量、无外部运行时依赖的 `.exe`，**强烈指定采用以下技术栈**：

* **核心语言与框架**：**C# / .NET 8 (`net8.0-windows10.0.19041.0`) + WPF**

  * 理由：与 [ArtIsWar/LEQControlPanel](https://github.com/ArtIsWar/LEQControlPanel) 完全同构；原生调用 Windows Core Audio COM API、注册表、P/Invoke 最稳定；支持 `PublishSingleFile=true` + `--self-contained true` 直接产出单一主程序 `.exe`，用户无需安装 .NET Runtime。

* **现代化 UI 组件库**：**WPF-UI (`WPF-UI` NuGet 包)**（Windows 11 Fluent Design 深色/浅色主题、现代导航栏、卡片、Snackbar 提示、托盘图标 `Hardcodet.NotifyIcon.Wpf`）。

* **音频底层与中继引擎**：

  * **NAudio (`NAudio.Wasapi` / `NAudio.CoreAudioApi`)**：用于枚举 `MMDevice`、读取设备 GUID/友好名称、实现低延迟 WASAPI Capture → Render 实时音频中继（Audio Relay）。

  * **自定义 COM Interop (`IPolicyConfig` / `IPropertyStore`)**：用于以编程方式切换默认音频设备、启用/禁用指定端点（替代手动打开 `mmsys.cpl`）、修改设备图标与名称、设置 8ch (7.1, 48kHz) 与 16ch (48kHz) 波形格式。

* **载荷释放、配置解析与可选在线更新**：`System.IO.Compression.ZipFile`、`System.Security.Cryptography.SHA256`、`System.Text.Json`、`HttpClient`（用于可选的调音库热更新）、`Markdig.Wpf`（用于美观渲染 `COD_SETTINGS.md` 和 `BF6_SETTINGS.md` 游戏内设置指南）。

* **日志与状态持久化**：`Serilog`（本地滚动日志，便于排障），状态文件保存至 `%LocalAppData%\ArtTuneOneClick\state.json`。

> **架构铁律**：软件必须配置 UAC 提权清单（`app.manifest` 中 `requestedExecutionLevel level="requireAdministrator"`），因为驱动安装、注册表 APO 注入、禁用/启用音频端点以及写入 `C:\Program Files\EqualizerAPO\config\` 均需要管理员权限。

## 4. 核心技术原理与自动化设计（Agent 必须精确实现）

### 4.1 底层目录与关键路径约定

严格遵循 [ArtTuneDB](https://github.com/ArtIsWar/ArtTuneDB) 的标准路径，确保与官方生态 100% 兼容：

| 资源类型 | 标准路径 | 
| ----- | ----- | 
| Equalizer APO 主配置文件 | `C:\Program Files\EqualizerAPO\config\config.txt` | 
| ArtTuneDB 根目录 | `C:\Program Files\EqualizerAPO\config\ArtTuneDB\` | 
| 全局输出增益文件（热重载） | `C:\Program Files\EqualizerAPO\config\ArtTuneDB\boost.txt` | 
| 调音配置库目录 | `C:\Program Files\EqualizerAPO\config\ArtTuneDB\library\` | 
| HeSuVi 主目录与 HRIR 目录 | `C:\Program Files\EqualizerAPO\config\HeSuVi\` 与 `...\HeSuVi\hrir\` | 
| ATK JSFX 插件目录 | `C:\Program Files\VSTPlugins\ReaPlugs\JS\Effects\ArtTuneKit\` | 
| ATK Spatial Engine VST 目录 | `C:\Program Files\VSTPlugins\ArtTuneKit\` | 

### 4.2 双链路 `config.txt` 原子生成规范

软件通过模板引擎 + 原子写入（写临时文件再替换）管理 `C:\Program Files\EqualizerAPO\config\config.txt`，Equalizer APO 会自动监听文件变化并毫秒级热重载，无需重启系统或游戏。

#### 8 声道链路（适用于 BF6 V0/V1、BO6 V6、BO7 V0/V3/V4、PS5-BO6 V6）

必须严格保持 **`PRE → HeSuVi → EQ → POST → BOOST`** 的加载顺序，且绝不可删除 `# DO NOT REMOVE HESUVI #` 注释行：

```
# ---- 8ch profile (Art Tune) ----
Device: Art Tune VB-Audio Virtual Cable {8CH_DEVICE_GUID}
# PRE HESUVI
Include: ArtTuneDB\library\<Game>\<Version>\<PreFile>.txt
# DO NOT REMOVE HESUVI #
Include: HeSuVi\hesuvi.txt
# EQ
Include: ArtTuneDB\library\<Game>\<Version>\eq\<SelectedEQ>.txt
# POST HESUVI
Include: ArtTuneDB\library\<Game>\<Version>\<PostFile>.txt
# OUTPUT BOOST
Include: ArtTuneDB\boost.txt
```

#### 16 声道链路（适用于 BO7 V5、MW4 V1）

不经过 HeSuVi，无 `_pre`/`_post` 拆分，直接由 ATK Spatial Engine Bravo 2.0（BO7 V5）或 Charlie 1.1（MW4 V1）独立完成空间渲染与响度控制：

```
# ---- 16ch profile (Art Tune +) ----
Device: Art Tune + VB-Audio Virtual Cable {16CH_DEVICE_GUID}
# 16ch TUNE
Include: ArtTuneDB\library\<Game>\<Version>\<16chFile>.txt
# EQ
Include: ArtTuneDB\library\<Game>\<Version>\eq\<SelectedEQ>.txt
# OUTPUT BOOST
Include: ArtTuneDB\boost.txt
```

> **关键规则**：
>
> 1. `{8CH_DEVICE_GUID}` 与 `{16CH_DEVICE_GUID}` 必须在运行时通过 Windows Core Audio API 动态解析当前机器上 VB-CABLE 对应端点的真实 Endpoint ID，**绝对禁止硬编码**。
>
> 2. 两条链路可同时保留在 `config.txt` 中（前提是两个端点均存在），由 `Device:` 行精确匹配激活设备。
>
> 3. `boost.txt` 仅含一行 `Preamp: {value:F1} dB`（默认 `0.0 dB`），安装/更新库时**永不覆盖**用户已调好的增益值。

### 4.3 8ch / 16ch 端点自动互斥切换引擎（消灭手动 `mmsys.cpl`）

根据 [ArtTuneDB](https://github.com/ArtIsWar/ArtTuneDB) 规范，使用 16 声道方案（BO7 V5 / MW4 V1）时，`Art Tune`（8ch）与 `Art Tune +`（16ch）**不能同时处于启用状态**。软件切换版本时必须自动执行以下事务：

| 切换目标 | `Art Tune` (8ch 端点) | `Art Tune +` (16ch 端点) | HeSuVi 预设 | LEQ 状态 | 
| ----- | ----- | ----- | ----- | ----- | 
| **8 声道方案**（如 BO7 V3、BF6 V1） | **自动启用**（设为 7.1 / 8ch / 48kHz） | 禁用或保持非激活 | 自动加载对应 `.lnk`/配置 | 按版本目录下的 `LEQ - *.txt` 自动开启并设定 Release Time（BO7 V4 为关闭） | 
| **16 声道方案**（BO7 V5、MW4 V1） | **自动禁用**（通过 `IPolicyConfig::SetEndpointVisibility(guid, false)`） | **自动启用**（设为 16ch / 48kHz） | 跳过（不加载） | **自动关闭**（16ch 引擎内置响度控制，不依赖 Windows LEQ） | 

### 4.4 内置低延迟 WASAPI 音频中继器（Audio Relay）

为了彻底消除小白配置 Voicemeeter 的门槛，软件内置一个轻量后台音频转发服务（借鉴 [ArtTuneKit Relay](https://www.youtube.com/watch?v=EB1RYlNkXTw) 思路）：

1. **输入端（Capture）**：以 WASAPI 捕获 `Art Tune Unified Output`（48kHz, Stereo/32-bit Float）。

2. **输出端（Render）**：实时低延迟转发至用户在软件中选定的物理耳机/DAC 设备（支持热插拔自动重连与缓冲区防爆音处理，目标端到端延迟 `< 10–20ms`）。

3. **混音器共存策略**：在部署预检时，若检测到用户已安装 **Elgato Wave Link** 或 **Voicemeeter Banana / Potato**，弹出清晰选项让用户选择「使用本软件内置一键中继（推荐小白）」或「保持我现有的 Wave Link / Voicemeeter 路由」。

### 4.5 动态调音库解析器（离线开箱 + 可选在线更新）

Agent 不得将游戏和版本列表写死在代码里，必须编写 `LibraryScanner` 动态解析 `ArtTuneDB\library\` 目录：

* **离线开箱即用 + 可选在线更新**：首次部署直接从随包内置的 `payloads/arttunedb/` 秒级释放完整调音库；用户后续如需同步最新游戏调音，可点击「检查调音库更新」，调用 GitHub API (`https://api.github.com/repos/ArtIsWar/ArtTuneDB/releases/latest`) 对比 `library\version.txt` 实现增量热更新（更新前自动备份旧库与用户 `eq\` 文件夹，绝不覆盖 `boost.txt`）。

* **目录与文件命名自动识别**：

  * 识别游戏目录：`MW4`、`BO7`、`BO6`、`BF6`、`PS5-BO6` 等一级目录。

  * 识别版本目录：`V0`、`V1`、`V3`、`V4`、`V5`、`V6` 等二级目录。

  * **自动判定 16ch 方案**：若目录下存在 `*_16ch_*.txt`，按正则解析维度：

    * **MW4 V1**：`MW4_V1_16ch_(?<Style>[^-]+)-(?<GunLevel>[^_]+)_HRIR-(?<Head>[^.]+)\.txt`

      * 6 种风格：`TheaterClear`（默认）、`TheaterClearPlus`、`ClassicLE`、`ClassicLEPlus`、`ClassicLERaw`、`ClassicLERawPlus`

      * 5 档自枪音量：`UltraLoGun`（默认）、`LoGun`、`MedGun`、`HiGun`、`ExtraHiGun`

      * 2 种 HRIR 头模：`KU100`（默认）、`KEMAR`

    * **BO7 V5**：`BO7_V5_16ch_(?<Style>[^-]+)-(?<GunLevel>[^.]+)\.txt`

      * 风格：`ClassicPlus`（默认）、`Classic`、`Open`、`Full`、`Competitive`（以及标注为 Deprecated 的 `Capped`、`Immersive`、`Balanced`，UI 中可折叠显示）

      * 5 档自枪音量：`UltraLoGun`（默认）、`LoGun`、`MedGun`、`HiGun`、`ExtraHiGun`

  * **自动判定 8ch 方案**：若目录下存在 `*_pre*.txt` 与 `*_post.txt`：

    * 扫描所有 `*_pre*.txt` 作为可选风格（如 BO7 V3 自动识别 `BO7_V3_pre.txt` \[Competitive 默认\]、`_clean`、`_streamer`、`_ultra`）。

    * 扫描 `LEQ - *.txt` 提取推荐 LEQ 模式与 Release Time。

    * 扫描 `*.lnk` 提取 HeSuVi 预设目标参数。

    * 扫描 `eq\*.txt` 列出用户已有耳机 EQ，始终提供 `eq\Flat_EQ.txt` 作为兜底选项。

    * 标注实验性版本（如 `BO7 V4` 标记为「实验性 / 不推荐日常使用」）。

## 5. 小白零门槛 UX/UI 设计规范

界面遵循“不出现任何专业黑话，只给清晰结果和一键操作”原则：

### 5.1 首次启动 3 步极简向导（Onboarding）

1. **第 1 步：选择你的耳机**：列出当前插在电脑上的物理播放设备，旁边带「播放测试音」按钮，小白听见声音点确认即可。

2. **第 2 步：一键全自动离线部署**：展示清晰的分步进度条（释放内置组件 → 安装虚拟声卡与 APO → 释放 ArtTuneDB 调音库、插件与 HRIR → 自动配置声道与中继）。全程读取本地载荷，无需等待外网下载；若驱动安装需要重启电脑，自动写入一次性开机续跑任务（`HKCU\...\RunOnce`），重启后自动弹出并无缝完成剩余步骤。

3. **第 3 步：选择主力游戏**：选择常玩的游戏（如 MW4 / Warzone、BO7、BF6），软件自动应用官方推荐默认档位（如 MW4 V1 `Theater Clear` + `UltraLoGun` + `KU100`），并弹出该游戏的**3 步游戏内设置对照卡**。

### 5.2 主界面功能布局

* **顶部实时状态栏（Status Bar）**：一目了然的绿/黄/红指示灯：

  * `音频引擎 (E-APO)` | `当前链路 (8ch Art Tune / 16ch Art Tune +)` | `音频中继 (Relay 运行中 -> 耳机名)` | `LEQ 状态` | `调音库版本 (如 2026.11-MW4，支持手动检查在线更新)`。

* **核心页面 1：一键调音切换（Profiles）**：

  * 顶部游戏卡片切换（MW4 / BO7 / BO6 / BF6 / PS5-BO6）。

  * 版本下拉/标签切换（自动标注「推荐 16ch」「经典 8ch」「实验性」）。

  * 动态参数区：

    * 16ch 模式显示：调音风格卡片（带通俗中文说明，如“影院清晰：脚步突出且安静不吵”）+ 自枪音量 5 档滑块 + HRIR 头模切换（KU100 / KEMAR）。

    * 8ch 模式显示：调音风格卡片 + LEQ 自动同步开关。

  * 底部常驻：**输出总音量增强（Output Boost）滑块**（-6 dB \~ +12 dB，实时写入 `boost.txt` 热生效）+ 「一键静音/旁路对比（A/B 盲听开关）」。

* **核心页面 2：耳机专属 EQ（Headphone EQ）**：

  * 默认使用 `Flat_EQ.txt`（开箱即用）。

  * 提供「导入我的 Squig.link EQ 文件」拖拽框（自动拷贝到当前版本 `eq\` 目录并生效）。

  * 提供「一键前往 Squig.link 生成专属 EQ」快捷按钮（自动打开浏览器至 `gadgetrytech.squig.link` 并高亮复制当前版本的 `*_Target_*.txt` 路径，同时可检索 `measurements/` 中的未收录耳机测量文件）。

* **核心页面 3：游戏内设置指南（Game Settings）**：

  * 直接可视化展示 `COD_SETTINGS.md` 与 `BF6_SETTINGS.md` 核心清单（如勾选清单式提示：COD 中输出设备选 `Art Tune +`、Speaker Output 必须选 `Windows Default`、关闭 `Enhanced Headphone Mode`；BF6 中选 `7.1 Surround`）。

* **核心页面 4：一键体检与修复（Health & Repair）**：

  * 一键检测 7 大健康项：Windows 更新是否冲掉 APO、设备 GUID 是否变化、8ch/16ch 互斥是否正确、声道数是否为 8ch/16ch 48kHz、VST/JSFX 文件是否完整、中继是否在运行、LEQ 状态是否匹配。

  * 发现任意红灯，点击「一键全部修复」直接从本地内置载荷自动恢复。

* **核心页面 5：设置与彻底卸载（Settings & Uninstall）**：

  * 开机自启、最小化到系统托盘、全局快捷键（一键切换预设 / 一键开关旁路）、备份/恢复个人 EQ、重新释放内置调音库、以及「一键干净卸载」（移除所有安装组件、清理注册表与虚拟设备并还原物理耳机为系统默认播放设备）。

## 6. 项目目录结构规范（Agent 严格照此建仓）

```
ArtTuneOneClick/
├── ArtTuneOneClick.sln
├── scripts/
│   └── fetch-payloads.ps1                  # 构建前一键拉取最新全部离线载荷并生成 manifest.json (SHA256)
├── payloads/                               # 打包进最终安装器的全量离线载荷（不提交大二进制到 Git，由脚本拉取）
│   ├── manifest.json                       # 各离线包版本与 SHA256 校验清单
│   ├── vbcable/                            # VB-CABLE 驱动安装包
│   ├── eapo/                               # Equalizer APO x64 安装包
│   ├── hesuvi/                             # HeSuVi + EAC_Default/Refined HRIR
│   ├── reaplugs/                           # ReaPlugs x64 安装包
│   ├── arttunedb/                          # ArtTuneDB 最新 Release Zip（含 library/jsfx/vst）
│   └── leq/                                # LEQControlPanel.exe
├── src/
│   └── ArtTuneOneClick/
│       ├── ArtTuneOneClick.csproj          # .NET 8 WPF, PublishSingleFile 配置
│       ├── app.manifest                    # requireAdministrator UAC 清单
│       ├── App.xaml / App.xaml.cs          # 启动入口、单实例锁、重启续跑检测、DI 容器
│       ├── Models/
│       │   ├── AppState.cs                 # 持久化用户状态（当前游戏/版本/风格/物理设备）
│       │   ├── TuneLibraryModels.cs        # Game, Version, TuneProfile, Style, GunLevel, HrirHead
│       │   ├── AudioEndpointInfo.cs        # GUID, Name, Channels, SampleRate, IsEnabled
│       │   └── DiagnosticResult.cs         # 体检项与修复动作定义
│       ├── Core/
│       │   ├── Native/
│       │   │   ├── PolicyConfigInterop.cs  # Windows IPolicyConfig COM（切换默认设备、启用/禁用端点、设置格式）
│       │   │   ├── AudioPropertyStore.cs   # 设备重命名与图标设置
│       │   │   └── RegistryHelper.cs       # Equalizer APO 注册表挂载与检查、RunOnce 续跑
│       │   ├── Installer/
│       │   │   ├── PayloadManager.cs       # 本地内置 payloads/ 校验、解压与路径解析
│       │   │   └── StackInstaller.cs       # 9 步离线全自动状态机安装引擎 + 断点续跑 + 彻底卸载
│       │   ├── Library/
│       │   │   ├── GitHubReleaseService.cs # 可选在线检查并增量更新 ArtIsWar/ArtTuneDB 最新 Release
│       │   │   ├── LibraryScanner.cs       # 动态扫描 library/ 构建完整调音树
│       │   │   └── EqManager.cs            # 管理 eq/ 目录与 Flat_EQ 兜底
│       │   ├── Audio/
│       │   │   ├── EndpointManager.cs      # 8ch/16ch 端点发现、声道校验与自动互斥开关
│       │   │   ├── EapoConfigGenerator.cs  # 原子生成 config.txt 与热更新 boost.txt
│       │   │   ├── HeSuViController.cs     # 8ch 模式下自动应用 HeSuVi 预设
│       │   │   ├── LeqController.cs        # 自动控制 LEQ 开关与 Release Time
│       │   │   └── WasapiRelayEngine.cs    # 低延迟 WASAPI 音频中继（替代 Voicemeeter）
│       │   └── Diagnostics/
│       │       └── HealthChecker.cs        # 7 项一键体检与离线自动修复引擎
│       ├── ViewModels/                     # MVVM (CommunityToolkit.Mvvm)
│       │   ├── MainViewModel.cs
│       │   ├── OnboardingViewModel.cs
│       │   ├── ProfilesViewModel.cs
│       │   ├── HeadphoneEqViewModel.cs
│       │   ├── GameSettingsViewModel.cs
│       │   └── DiagnosticsViewModel.cs
│       ├── Views/                          # WPF-UI Fluent 页面与系统托盘菜单
│       └── Resources/                      # 图标、音频测试样例 (.wav)、中/英本地化字典
├── tests/
│   └── ArtTuneOneClick.Tests/              # xUnit 单元测试（解析器、config.txt 生成器、状态机）
├── installer/
│   └── ArtTuneOneClick_AllInOne.iss        # Inno Setup 全量离线一体安装包脚本（产出单一 Setup.exe）
└── .github/
    └── workflows/
        └── build-release.yml               # GitHub Actions 自动拉取载荷、编译并打包最终一体 .exe
```

## 7. 分阶段 Agent 开发执行计划（Milestones & DoD）

> **给 Agent 的执行指令**：严格按 Milestone 1 → Milestone 6 顺序推进。每个阶段完成后必须运行对应的编译与测试命令验证通过（Definition of Done），再进入下一阶段。**严禁使用假数据或空壳函数敷衍核心逻辑**。

### Milestone 1：工程骨架、离线载荷拉取脚本与核心数据模型

* **目标**：搭建 `.NET 8 WPF` 解决方案，配置管理员提权、状态持久化，并完成构建期一键拉取全部离线载荷的脚本。

* **具体任务**：

  1. 初始化 `ArtTuneOneClick.sln`、主项目 `ArtTuneOneClick.csproj`（引入 `WPF-UI`、`CommunityToolkit.Mvvm`、`NAudio`、`Serilog`、`Hardcodet.NotifyIcon.Wpf`、`Markdig.Wpf`）和测试项目 `ArtTuneOneClick.Tests`。

  2. 配置 `app.manifest` 强制管理员权限运行，在 `App.xaml.cs` 中实现全局 Mutex 单实例保护（二次启动时唤醒已有窗口）与未捕获异常友好弹窗。

  3. 实现 `AppState` 持久化读写（`%LocalAppData%\ArtTuneOneClick\state.json`）及操作系统版本检查（拦截非 Windows 10/11 x64 或 ARM64 系统并给出明确中文提示）。

  4. 编写 `scripts/fetch-payloads.ps1`：自动从官方源与 `ArtIsWar/ArtTuneDB` 最新 Release 下载 VB-CABLE、Equalizer APO、HeSuVi、HRIR、ReaPlugs、LEQControlPanel、ArtTuneDB 完整包至 `payloads/`，并生成 `payloads/manifest.json`（含文件名、版本号、SHA256）。

* **验收标准（DoD）**：运行 `scripts/fetch-payloads.ps1` 后 `payloads/` 齐全且 `manifest.json` 校验通过；`dotnet build -c Release` 零报错；运行后弹出深色 Fluent 风格主窗口。

### Milestone 2：Windows 音频底层操控层与 WASAPI 音频中继器

* **目标**：攻克最核心的 Windows 底层音频控制能力，实现无需 `mmsys.cpl` 和无需 Voicemeeter 的核心基础。

* **具体任务**：

  1. 实现 `PolicyConfigInterop.cs`：封装 Windows 10/11 兼容的 `IPolicyConfig` / `IPolicyConfigVista` COM 接口，支持：

     * `SetDefaultEndpoint(deviceId, role)`

     * `SetEndpointVisibility(deviceId, bool visible)`（用于自动禁用/启用 `Art Tune` 8ch 端点）

     * `SetDeviceFormat(deviceId, channels, sampleRate, bitsPerSample)`（用于自动配置 8ch 7.1 48kHz 与 16ch 48kHz）

  2. 实现 `EndpointManager.cs`：通过 NAudio `MMDeviceEnumerator` 枚举全部播放/录音设备，精准识别 `Art Tune`、`Art Tune +`、`Art Tune Unified Output` 并提取真实 GUID。

  3. 实现 `WasapiRelayEngine.cs`：使用 `WasapiCapture` 采集 `Art Tune Unified Output` → `BufferedWaveProvider`（动态防溢/防欠载缓冲）→ `WasapiOut` 输出到用户选定的物理耳机；支持实时切换物理输出设备、静音旁路（Bypass）、热插拔重连与音频电平指示（VU Meter）。

* **验收标准（DoD）**：单元测试覆盖设备匹配逻辑；在 Windows 真机环境下，可一键启用/禁用指定虚拟端点，且开启 Relay 后音频可低延迟无杂音路由至物理耳机。

### Milestone 3：ArtTuneDB 动态库管理与 `config.txt` / HeSuVi / LEQ 切换引擎

* **目标**：实现离线调音库释放、动态解析、一键无感切换所有游戏/版本/风格，以及可选在线更新。

* **具体任务**：

  1. 实现 `LibraryScanner.cs`：完整解析 `library\` 下的 8ch 与 16ch 目录树，正确识别 `MW4 V1`（6 风格 × 5 枪声 × 2 HRIR）、`BO7 V5`（8 风格 × 5 枪声，区分推荐与 Deprecated）、`BO7 V3`（4 风格）、`BO7 V4`（标记实验性）、`BF6`、`BO6` 等，并提取 `LEQ - *.txt`、`*.lnk`、`*_Target_*.txt` 与 `eq\*.txt`。

  2. 实现 `EapoConfigGenerator.cs`：根据用户选择原子生成 `config.txt`（严格遵守 4.2 节的 8ch/16ch 格式与 `Device:` GUID 绑定），并实现 `UpdateBoostDb(double db)` 实时写入 `boost.txt`。

  3. 实现 `HeSuViController.cs` 与 `LeqController.cs`：切换 8ch 版本时自动同步 HeSuVi 预设并按规则配置 LEQ（含 Release Time）；切换 16ch 版本时自动禁用 `Art Tune` 端点并关闭 LEQ。

  4. 实现 `GitHubReleaseService.cs`：作为可选功能，供用户联网时一键拉取 `ArtIsWar/ArtTuneDB` 最新 Release（更新前自动备份 `eq\`，绝不覆盖 `boost.txt`）。

* **验收标准（DoD）**：编写完整的 xUnit 测试，用模拟 `library/` 目录验证所有游戏/版本的解析结果，以及生成的 `config.txt` 字符串 100% 符合 [ArtTuneDB](https://github.com/ArtIsWar/ArtTuneDB) 规范。

### Milestone 4：9 步全自动离线部署引擎、重启续跑与一键卸载

* **目标**：把原本复杂的 9 步流程 + 手动操作封装为全离线、全自动、防中断的状态机。

* **具体任务**：

  1. 实现 `PayloadManager.cs`：读取程序同级 `payloads/` 目录并校验 `manifest.json` 完整性，提供解压与安装路径解析。

  2. 实现 `StackInstaller.cs` 状态机，全程基于本地 `payloads/` 顺序执行并持久化每一步状态：

     * Step 1：环境预检（检测是否已有 Wave Link / Voicemeeter Banana/Potato；检测旧版已退役的 VB-Audio Hi-Fi Cable 并自动清理）。

     * Step 2：从 `payloads/vbcable/` 静默安装 VB-CABLE 驱动，自动重命名三个端点（`Art Tune`、`Art Tune +`、`Art Tune Unified Output`）并设置图标。

     * Step 3：默认启用内置 WASAPI Relay（跳过 Voicemeeter）；仅当用户主动勾选“使用传统 Voicemeeter”且无现有混音器时，从 `payloads/voicemeeter/` 安装并重命名端点。

     * Step 4：从 `payloads/reaplugs/` 静默安装 ReaPlugs 至 `C:\Program Files\VSTPlugins\ReaPlugs\`。

     * Step 5：从 `payloads/eapo/` 静默安装 Equalizer APO，自动为 `Art Tune` 与 `Art Tune +` 写入 APO 注册表挂载并重启 Windows Audio (`Audiosrv`) 服务使之生效。

     * Step 6：从 `payloads/hesuvi/` 释放 HeSuVi 与 `EAC_Default.wav`、`EAC_Refined.wav`（48kHz / 44.1kHz）至 `HeSuVi\hrir\`。

     * Step 7：从 `payloads/arttunedb/` 释放完整调音库至 `ArtTuneDB\library\`、JSFX 至 `...\ReaPlugs\JS\Effects\ArtTuneKit\`、VST 至 `...\VSTPlugins\ArtTuneKit\`，初始化 `boost.txt`（0 dB）。

     * Step 8：从 `payloads/leq/` 部署 [LEQ Control Panel](https://github.com/ArtIsWar/LEQControlPanel)，为 `Art Tune` 端点启用 LEQ 支持。

     * Step 9：自动设置默认 8ch/16ch 声道格式，应用用户选定游戏的推荐默认方案，启动内置 WASAPI Relay。

  3. 实现 **重启续跑机制**：若安装 VB-CABLE 或 Equalizer APO 需要重启电脑，自动保存当前 Step 至 `state.json` 并写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\RunOnce`，重启登录后自动拉起软件继续完成剩余步骤，完成后清除 `RunOnce` 键。

  4. 实现 **一键干净卸载**：停止 Relay，恢复用户物理耳机为系统默认播放设备，卸载相关组件并清理 `ArtTuneDB` 文件夹，提示重启。

* **验收标准（DoD）**：在**断网**的干净 Windows 10/11 虚拟机或真机中，点击一次「一键部署」可端到端跑通全部步骤（含重启后自动接管），无需用户敲任何命令或手动修改系统设置。

### Milestone 5：小白极简 UI、耳机 EQ、游戏设置指南与一键体检修复

* **目标**：完成全部可视化界面、托盘常驻、快捷键与自愈体检能力。

* **具体任务**：

  1. 实现 3 步首次启动向导（`OnboardingView`），含耳机测试音播放。

  2. 实现主界面全部 5 个模块：`ProfilesView`（卡片式一键切游戏/版本/风格/枪声/HRIR + Boost 滑块 + A/B 旁路对比）、`HeadphoneEqView`（拖拽导入 EQ + Squig.link 一键跳转 + Flat_EQ 兜底）、`GameSettingsView`（Markdown 渲染 `COD_SETTINGS.md` / `BF6_SETTINGS.md` 清单）、`DiagnosticsView`（7 项体检红绿灯 + 本地离线一键修复）、`SettingsView`（自启、托盘、全局快捷键、备份还原、彻底卸载）。

  3. 实现系统托盘右键菜单：快速切换收藏预设、一键开关旁路、一键开启/关闭软件、显示主界面。

* **验收标准（DoD）**：界面无阻塞主线程卡顿（所有 IO/安装均 `async/await`），所有核心按钮均有清晰的中文提示与异常兜底说明。

### Milestone 6：全量离线一体 `.exe` 打包与 CI/CD 交付

* **目标**：产出真正“一个 `.exe` 搞定一切”的离线一体安装程序与绿色便携包，并完成全链路 QA 验收。

* **具体任务**：

  1. 发布自包含单文件主程序 `ArtTuneOneClick.exe`：

     ```
     dotnet publish src/ArtTuneOneClick/ArtTuneOneClick.csproj `
       -c Release `
       -r win-x64 `
       --self-contained true `
       -p:PublishSingleFile=true `
       -p:IncludeNativeLibrariesForSelfExtract=true `
       -p:EnableCompressionInSingleFile=true `
       -p:PublishTrimmed=false `
       -o dist/app
     ```

  2. 编写 `installer/ArtTuneOneClick_AllInOne.iss`（Inno Setup 6 脚本，开启 LZMA2 高压缩）：
     * 将 `dist/app/ArtTuneOneClick.exe` 与整个 `payloads/` 目录打包进**单一可执行文件 `dist/ArtTuneOneClick_AllInOne_Setup.exe`**。
     * 配置 `PrivilegesRequired=admin`，安装完成后自动勾选启动 `ArtTuneOneClick.exe` 直接进入 3 步向导，同时创建桌面快捷方式与标准卸载入口。

  3. 编写 `.github/workflows/build-release.yml`：在 GitHub Actions `windows-latest` 环境自动执行 `fetch-payloads.ps1` → `dotnet test` → `dotnet publish` → `ISCC.exe` 编译 Inno Setup → 上传最终成品 `ArtTuneOneClick_AllInOne_Setup.exe`。

* **验收标准（DoD）**：`dotnet test` 100% 通过；将 `ArtTuneOneClick_AllInOne_Setup.exe` 拷入一台**无 .NET 运行时且断网**的纯净 Windows 10/11 x64 电脑，双击即可完整安装、部署并正常出声。

## 8. 关键避坑清单（Agent 开发必看）

1. **离线载荷完整性与静默安装参数验证**：每个内置安装器的静默参数不同（如 Equalizer APO / ReaPlugs 为 NSIS `/S`，VB-CABLE 为 `VBCABLE_Setup_x64.exe -i -h`），Agent 在集成每个载荷时必须验证静默安装不会弹出阻塞式交互窗口，且执行前通过 `manifest.json` 校验 SHA256，防止包损坏导致静默失败。

2. **Equalizer APO 被 Windows 大版本更新重置**：这是用户最常遇到的“突然没效果”原因。`HealthChecker` 必须检查 `HKLM\SOFTWARE\EqualizerAPO\Child APOs` 以及对应音频端点的 `FxProperties` 注册表项，若缺失则直接调用 `Configurator.exe` 或修复注册表并重启 `Audiosrv` 服务。

3. **16ch 与 8ch 切换时的游戏音频断流处理**：自动禁用 `Art Tune` 或启用 `Art Tune +` 时，若游戏正在运行，软件应在 UI 上给出温和提示（“已切换至 16 声道引擎，请确认游戏内音频输出已选择 Art Tune +，若游戏正在运行建议切回大厅或重启游戏生效”）。

4. **杀毒软件误报防护**：自包含单文件 `.exe` 若使用 `PublishTrimmed=true` 或压缩壳（如 UPX）极易触发 Windows Defender 误报，因此**严禁使用 UPX 加壳**，且保留标准版本信息（`AssemblyTitle`、`Product`、`Company`、`FileVersion`）。

## 9. 最终交付验收测试清单（QA Checklist）

Agent 交付最终 `.exe` 前，必须逐项确认以下场景全部通过：

| 测试项 | 验收动作 | 预期结果 | 
| ----- | ----- | ----- | 
| 断网纯净环境启动 | 在**无 .NET 运行时且断网**的 Win10/11 x64 机器双击 `ArtTuneOneClick_AllInOne_Setup.exe` | 自动请求 UAC 管理员权限，释放程序与内置载荷并进入中文 3 步向导 | 
| 离线一键全自动部署 | 选定物理耳机后点击「一键安装并配置」 | 全程离线跑完 9 步（需重启则自动续跑），无需联网、无需手动点任何第三方安装弹窗 | 
| 16ch 方案一键切换 | 切换至 `MW4 V1 -> Theater Clear -> UltraLoGun -> KU100` | `Art Tune` 自动被禁用、`Art Tune +` 启用且为 16ch 48kHz、LEQ 自动关闭、`config.txt` 正确指向 16ch 文件、耳机实时有声 | 
| 8ch 方案一键切换 | 切换至 `BO7 V3 -> Competitive` | `Art Tune` 自动启用且为 8ch 7.1 48kHz、HeSuVi 预设生效、LEQ 自动开启并设为 Release Time 2、`config.txt` 5 段顺序完整 | 
| 实时增益与旁路 | 拖动 `Output Boost` 滑块或点击「A/B 旁路」 | `boost.txt` 实时更新，耳机内声音音量/效果在 1 秒内无爆音热切换 | 
| 可选在线更新调音库 | 联网后点击「检查调音库更新」 | 自动备份用户 `eq\` 文件，拉取最新 Release 并保留 `boost.txt` 数值 | 
| 一键体检与修复 | 手动改坏 `config.txt` 或在 `mmsys.cpl` 同时启用两个设备后点「一键修复」 | 体检准确标红异常项，直接从本地载荷一键修复并全部变绿 | 
| 一键彻底卸载 | 点击「彻底卸载」 | 停止中继，物理耳机恢复为系统默认设备，相关虚拟设备与文件清理干净 | 
