# ArtTune One-Click 开发接续

先阅读 `docs/AGENT_HANDOFF.md`、`README.md` 和 `QA-REPORT.md`。本项目是 Windows x64 的 .NET 8 WPF 应用，当前版本 0.1.9。

- 原作署名为 YouTube 的 ArtIsWar，leegro 负责二次封装开发。保留源码、UI、安装包及第三方许可证的署名。
- 优先在临时目录、`.local/` 或 `--preview` 中验证。调试源码不等同于允许安装／卸载用户主机驱动、修改现场注册表、切换默认设备或重启机器；现场操作按用户明确授权范围执行。
- MMDevices 仅访问已识别的 VB-CABLE 端点，使用 QueryValues / SetValue。不要重新引入 Render 整树遍历、整个 FxProperties 的递归删除或宽泛 ACL 修改。
- 保留个人 EQ、状态迁移、原始备份、安装检查点与未完成撤销状态。不要用重新安装掩盖未恢复的异常。
- BO7 8 声道指南按用户需求为 Art Tune / 7.1；BO7 V5 与 MW4 16 声道为 Art Tune + / Windows Default。上游通用文档的措辞差异已记录，不要不加说明地覆盖。
- 程序更新与调音库更新独立。当前没有公共更新源，不能写成已对用户启用。安装程序前必须完成下载校验并取得产品界面中的用户确认。
- 修改后执行相应检查。完整发布使用 `scripts/build.ps1`，会执行测试、发布主程序、编译完整安装包及生成校验值。当前基线为 195 项测试通过；隔离测试不代表真实硬件已验收。
- 驱动和大体积离线载荷不提交 Git；`payloads/manifest.json` 与获取脚本需要跟踪。日志、运行数据、个人设备信息和凭据不进入仓库。
