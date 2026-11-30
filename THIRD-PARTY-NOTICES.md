# Third-party components

ArtTune One-Click is an independent community implementation, not the official ArtTuneKit product. All original names and trademarks belong to their respective owners.

Original ArtTune tuning work and upstream project: **ArtIsWar**, the creator at https://youtube.com/artiswar (https://github.com/ArtIsWar/ArtTuneDB). Chinese interface, automation and secondary packaging development: **leegro**.

ArtTune 原作者：YouTube 的 **ArtIsWar**。中文界面、自动化与二次封装开发：**leegro**。下列组件的其他作者与许可证分别保留。

The native C# LEQ integration follows the upstream engine's enable/release-time registry value policy under this project's GPL-3.0 distribution. The bundled original LEQ-Engine.ps1 is preserved unchanged.

| Component | Source / license information |
| --- | --- |
| ArtTuneDB, JSFX, HRIR and spatial VSTs | https://github.com/ArtIsWar/ArtTuneDB — GPL-3.0; preserve the licenses in the release archive |
| LEQ Control Panel and embedded LEQ-Engine.ps1 | https://github.com/ArtIsWar/LEQControlPanel — Copyright © 2025–2026 ArtIsWar LLC, GPL-3.0; the engine is included unchanged |
| Equalizer APO | https://sourceforge.net/projects/equalizerapo/ — GPL-2.0-or-later; registry layout follows DeviceAPOInfo.cpp from its source |
| HeSuVi | https://sourceforge.net/projects/hesuvi/ — preserve the bundled project notices |
| VB-CABLE | https://vb-audio.com/Cable/ — VB-Audio proprietary donationware; original package and terms are preserved |
| ReaPlugs | https://www.reaper.fm/reaplugs/ — Cockos proprietary freeware; original installer terms apply |
| Microsoft Visual C++ runtime | https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist — Microsoft redistributable terms |
| 7-Zip bootstrap and extractor | https://www.7-zip.org/ — LGPL/BSD/unRAR restrictions; license files remain in the original package |
| .NET / WPF | https://github.com/dotnet — MIT and component notices |
| WPF-UI | https://github.com/lepoco/wpfui — MIT |
| NAudio | https://github.com/naudio/NAudio — MIT |
| CommunityToolkit.Mvvm | https://github.com/CommunityToolkit/dotnet — MIT |
| Serilog | https://github.com/serilog/serilog — Apache-2.0 |
| Hardcodet.NotifyIcon.Wpf | https://github.com/hardcodet/wpf-notifyicon — CPOL; see package license |
| Markdig.Wpf | https://github.com/Kryptos-FR/markdig.wpf — MIT |
| GadgetryTech measurement catalog and frequency responses | https://gadgetrytech.squig.link/ and https://gadgetrytech.squig.link/headsets/ — model metadata snapshot is bundled; raw measurement curves are fetched on request and cached locally. Measurement contributors retain their rights; generated files record the measurement source and variant. |
| RBJ biquad equations | https://www.w3.org/TR/audio-eq-cookbook/ — Audio EQ Cookbook, Robert Bristow-Johnson / W3C. The native C# optimizer is implemented in this project; it does not bundle AutoEq Python code or the Squig.link website optimizer. |

The generated payload manifest records the exact download URLs, versions, sizes and SHA256 digests. This build follows the requested personal-use bundle. Public redistribution of third-party proprietary installers requires following their own distribution terms. Source code is provided alongside the application under GPL-3.0 to preserve the embedded LEQ engine's terms.
