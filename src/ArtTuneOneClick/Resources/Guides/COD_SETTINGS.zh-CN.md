# 使命召唤：当前预设的游戏内设置

本页跟随你在程序中选择的游戏和调音版本，中文说明保留英文选项名方便对照。不要将 MW4 或 BO7 V5 的 16 声道设置套到 BO7 的 8 声道版本。

## 先检查这三项

1. 游戏声音设备（Game Sound Device）选择 **{{GAME_DEVICE}}**。
2. 扬声器输出（Speaker Output）选择 **{{SPEAKER_LAYOUT}}**。
3. 关闭增强耳机模式（Enhanced Headphone Mode，有该选项时）与单声道音频（Mono Audio）。

{{VERSION_NOTE}}

## 当前版本音频设置

| 游戏选项 | 设置值 | 说明 |
|---|---|---|
| 游戏声音设备（Game Sound Device） | **{{GAME_DEVICE}}** | 必须进入当前预设的处理端点 |
| 扬声器输出（Speaker Output） | **{{SPEAKER_LAYOUT}}** | 按当前 8／16 声道预设设置 |
| 主音量（Master Volume） | **100** | 上游推荐；先降低耳机音量，通过程序聆听音量控制最终输出 |
| 效果音量（Effects Volume） | **100** | 给调音链保留完整输入 |
| 对话音量（Dialog Volume） | **100** | 可按偏好调整 |
| 音乐音量（Music Volume） | **0** | 竞技玩法推荐 |
| 菜单音乐（Menu Music Volume） | **0** | 竞技玩法推荐 |
| 音频混音（Audio Mix） | **{{AUDIO_MIX}}** | 推荐起点，可按偏好调整 |
| 增强耳机模式（Enhanced Headphone Mode） | **关闭（OFF）** | 有该选项时关闭，避免提前处理空间信号 |
| 非对称听力补偿（Asymmetrical Hearing Compensation） | **关闭（OFF）** | 有该选项时关闭，保持左右平衡 |
| 单声道音频（Mono Audio） | **关闭（OFF）** | 保留方向信息 |

BO6 没有增强耳机模式和非对称听力补偿选项，可跳过这两项。表中的中文是说明性翻译，游戏不同版本的中文名称可能略有差异。

## 常用版本对应关系

| 调音版本 | 游戏声音设备 | 扬声器输出 |
|---|---|---|
| MW4 V1 · 16 声道 | Art Tune + | Windows 默认（Windows Default） |
| BO7 V0–V4 · 8 声道 | Art Tune | 7.1 声道（7.1 Surround） |
| BO7 V5 · 16 声道 | Art Tune + | Windows 默认（Windows Default） |

本应用的 BO7 8 声道指南按 7.1 明确布局说明。上游当前通用指南使用 Windows Default 跟随 Art Tune 的 7.1 格式；如果游戏仅提供 Windows Default，请确认 Windows 中 Art Tune 已设置为 7.1，再使用该选项。16 声道预设始终保留 Windows Default。

## 语音聊天

语音聊天输出设备（Voice Chat Output Device）选择 **物理耳机**；使用 Voicemeeter 时选择用于日常声音的 Voicemeeter 播放输入。聊天声音应绕过 Art Tune／Art Tune +，避免队友语音也被游戏调音处理。

## 切换版本后再确认

从 8 声道切到 16 声道预设，或反向切换后，游戏声音设备与扬声器输出都要对应修改。正在对局时先回到大厅；必要时重新启动游戏，让它重新读取设备格式。

Windows Default 指的是游戏内的 Speaker Output 选项。游戏声音设备仍需明确选择 Art Tune／Art Tune +，无需把 Windows 整个系统的默认播放设为 Art Tune。

增强耳机模式、单声道和额外听力补偿会改变进入处理链的空间信号。音乐设为 0 可以减少脚步声被遮盖。原始上游 COD_SETTINGS.md 保留在调音库中，可与本页对照。