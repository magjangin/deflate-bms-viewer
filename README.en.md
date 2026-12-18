[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# deflate-bms-viewer

A standalone bundle BMS viewer & exporter for **DEFLATE (`dizzylab.castor`)**.

## Features
- Scans and extracts Koreography charts (`ez`/`nm`/`hd`), audio (`.ogg`) and cover art (`.jpg`/`.png`) for 119 songs directly from `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets_all_*.bundle`, without running the game
- Parses `Koreography` / `KoreographyTrackBase` (`hihat_1~4`, `kick_left/right`, `snare_left/right`, `drop`) and restores the BPM from the `beat` track
- Converts to `.bms` in the `#BMSEDITER_PROFILE deflate` format (channels `16, 11, 12, 13, 14`, `#WAV01~09` short notes, `#WAV0A~0P` hold pairs)
- Whole-folder export: `.bms` for every difficulty + `music.ogg` (lossless conversion with Fmod5Sharp) + `cover.png`

## Tech Stack
- `.NET 10.0`
- `Avalonia 12.2.1`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## Build & Run
```powershell
dotnet build DeflateBmsViewer.csproj -c Release
dotnet run --project DeflateBmsViewer.csproj -c Release
```
