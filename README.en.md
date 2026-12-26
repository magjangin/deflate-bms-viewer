[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# deflate-bms-viewer

A standalone bundle BMS viewer & exporter for **DEFLATE (`dizzylab.castor`)**.

## Features
- Song list: jackets on the left like the in-game list, with song title, artist and levels; search by title, artist or ID
- Scans and extracts Koreography charts (`ez`/`nm`/`hd`), audio (`.ogg`) and cover art (`.jpg`/`.png`) for 119 songs directly from `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets__track_*.bundle` (with fallback to legacy `defaultlocalgroup_assets_all_*.bundle`), without running the game
- Parses `Koreography` / `KoreographyTrackBase` (`hihat_1~4`, `kick_left/right`, `snare_left/right`, `drop`) and restores the BPM from the `beat` track
- Converts to `.bms` in the `#BMSEDITER_PROFILE deflate` format (channels `16, 11, 12, 13, 14`, `#WAV01~09` short notes, `#WAV0A~0P` hold pairs)
- Whole-folder export: `.bms` for every difficulty + `music.ogg` (lossless conversion with Fmod5Sharp) + `cover.png`

## Tips
- Pick the game folder with **폴더 찾기…** (Browse) or drop it onto the window.
- Shortcuts: `Ctrl+F` search, `Ctrl+E` extract to a folder, `Ctrl+S` export `.bms`, `F5` rescan

## BMS Output Rules
- Channels and keysound codes follow the `#BMSEDITER_PROFILE` format above.
- Audio offset: measure 0 is the start sample of the first `mTempoSections` entry; earlier notes are shifted by whole measures and the offset accounts for it. `#BMSEDITER_OFFSET <ms>` is written right below `#BMSEDITER_PROFILE` in `0.####` format and omitted when 0 (editor rule: chart time = audio time + ms/1000, limited to ±60000 ms).
- Collisions: events that land on the same channel and slot (768 per measure) are never overwritten. A hold end wins and the following hold start/note is moved 1/768 measure later; distinct times that round to the same slot go to neighboring slots in time order. Simultaneous notes go to the 2P spare channels (`26/21/22/23/24`); a hold checks both its start and end and is placed on a single channel (1P or 2P). Truly simultaneous notes that still cannot be placed are merged, and the status bar shows a "N notes overlapped and were merged" warning.
- BPM table: BPM values are rounded to the printed precision (3 decimals) and registered once in `#BPM01-FF`; beyond 255 distinct values the remaining changes cannot be written and a warning is shown.
- File names: Windows-invalid characters in bundle/asset names (`<>:"/\|?*`, control characters) become `_`, trailing dots/spaces are removed, reserved names (`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1-9`, `LPT1-9`) get a `_` prefix, and duplicates within one folder export become `name (2).bms`.

## Known Limitations
- In chained holds (end and next start at the same instant) the next start is written 1/768 measure late.
- For songs whose BPM is read from the `beat` track, measure 0 stays at audio 0 s and only the BPM of the opening measure is adjusted so that the first bar line falls on a measure line. The opening BPM can therefore differ from `#BPM`, and notes inside that opening measure may sit slightly off the beat lines (note timing is kept).
- Simultaneous notes for which both the 1P and 2P channels are taken are merged with a warning.

## Tech Stack
- `.NET 10.0`
- `Avalonia 12.2.2`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## Build & Run
```powershell
dotnet build DeflateBmsViewer.csproj -c Release
dotnet test DeflateBmsViewer.Tests/DeflateBmsViewer.Tests.csproj -c Release
dotnet run --project DeflateBmsViewer.csproj -c Release
```
