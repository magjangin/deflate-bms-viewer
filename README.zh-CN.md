[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# deflate-bms-viewer

**DEFLATE (`dizzylab.castor`)** 专用的独立资源包 BMS 查看器与导出工具。

## 主要功能
- 曲目列表：像游戏里一样在最左侧显示封面，并列出曲名、艺术家和难度；可按曲名、艺术家或 ID 搜索。
- 无需启动游戏，直接从 `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets__track_*.bundle`（兼容旧版 `defaultlocalgroup_assets_all_*.bundle`）扫描并提取 119 首曲目的 Koreography 谱面（`ez`/`nm`/`hd`）、音频（`.ogg`）和封面图（`.jpg`/`.png`）
- 解析 `Koreography` / `KoreographyTrackBase`（`hihat_1~4`、`kick_left/right`、`snare_left/right`、`drop`），并根据 `beat` 轨道还原 BPM
- 转换为 `#BMSEDITER_PROFILE deflate`（`16, 11, 12, 13, 14` 通道，`#WAV01~09` 单键，`#WAV0A~0P` 长按对）格式的 `.bms`
- 整个文件夹导出：所有难度的 `.bms` + `music.ogg`（用 Fmod5Sharp 无损转换）+ `cover.png`

## 使用提示
- 用 **폴더 찾기…**（浏览）选择游戏文件夹，或直接把文件夹拖到窗口上。
- 快捷键：`Ctrl+F` 搜索，`Ctrl+E` 整个文件夹导出，`Ctrl+S` 导出 `.bms`，`F5` 重新扫描

## BMS 输出规则
- 通道和键音代码遵循上述 `#BMSEDITER_PROFILE` 格式。
- 音频偏移: 第 0 小节为第一个 `mTempoSections` 区间的起始采样，更早的音符按整小节后移，并相应计入偏移。`#BMSEDITER_OFFSET <ms>` 以 `0.####` 格式写在 `#BMSEDITER_PROFILE` 正下方，为 0 时省略（编辑器规则: 谱面时间 = 音频时间 + ms/1000，限制 ±60000ms）。
- 冲突处理: 落在同一通道同一位置（每小节 768 分）的事件不会被覆盖。长按结尾优先，紧随其后的长按开头/音符后移 1/768 小节；因取整而重叠的不同时刻按时间顺序放到相邻位置。同一时刻的音符转到 2P 备用通道（`26/21/22/23/24`），长按会同时检查开头和结尾，只放在一个通道（1P 或 2P）上。仍无法放置的真正同时音符会被合并，状态栏显示“N 个音符重叠已合并”警告。
- BPM 表: BPM 值按输出精度（小数点后 3 位）取整后不重复地登记到 `#BPM01~FF`，超过 255 种时之后的变化无法输出并显示警告。
- 文件名: 资源包/资源名中的 Windows 非法字符（`<>:"/\|?*`、控制字符）替换为 `_`，去除末尾的点和空格，保留名（`CON`、`PRN`、`AUX`、`NUL`、`CONIN$`、`CONOUT$`、`COM1~9`、`LPT1~9`）前加 `_`；同一次文件夹导出中重名的文件保存为 `名称 (2).bms`。

## 已知限制
- 连续长按（结尾与下一个开头同一时刻）中，下一个开头会延后 1/768 小节记录。
- 从 `beat` 轨道读取 BPM 的歌曲，第 0 小节仍放在音频 0 秒，只调整开头小节的 BPM，使第一条横线落在小节线上。因此 `#BPM` 与开头的 BPM 可能不同，开头小节内的音符可能与拍线略有偏差（音符时机保持不变）。
- 1P 和 2P 通道都被占用的同时音符会被合并并显示警告。

## 技术栈
- `.NET 10.0`
- `Avalonia 12.2.2`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## 构建与运行
```powershell
dotnet build DeflateBmsViewer.csproj -c Release
dotnet test DeflateBmsViewer.Tests/DeflateBmsViewer.Tests.csproj -c Release
dotnet run --project DeflateBmsViewer.csproj -c Release
```
