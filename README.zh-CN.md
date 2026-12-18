[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# deflate-bms-viewer

**DEFLATE (`dizzylab.castor`)** 专用的独立资源包 BMS 查看器与导出工具。

## 主要功能
- 无需启动游戏，直接从 `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets_all_*.bundle` 扫描并提取 119 首曲目的 Koreography 谱面（`ez`/`nm`/`hd`）、音频（`.ogg`）和封面图（`.jpg`/`.png`）
- 解析 `Koreography` / `KoreographyTrackBase`（`hihat_1~4`、`kick_left/right`、`snare_left/right`、`drop`），并根据 `beat` 轨道还原 BPM
- 转换为 `#BMSEDITER_PROFILE deflate`（`16, 11, 12, 13, 14` 通道，`#WAV01~09` 单键，`#WAV0A~0P` 长按对）格式的 `.bms`
- 整个文件夹导出：所有难度的 `.bms` + `music.ogg`（用 Fmod5Sharp 无损转换）+ `cover.png`

## 技术栈
- `.NET 10.0`
- `Avalonia 12.2.1`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## 构建与运行
```powershell
dotnet build DeflateBmsViewer.csproj -c Release
dotnet run --project DeflateBmsViewer.csproj -c Release
```
