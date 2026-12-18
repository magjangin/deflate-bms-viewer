[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# deflate-bms-viewer

**DEFLATE (`dizzylab.castor`)** 専用のスタンドアロン・バンドル BMS ビューア & エクスポーターです。

## 主な機能
- `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets_all_*.bundle` から 119 曲の Koreography 譜面（`ez`/`nm`/`hd`）、オーディオ（`.ogg`）、カバー画像（`.jpg`/`.png`）を、ゲームを起動せずに直接スキャン・抽出
- `Koreography` / `KoreographyTrackBase`（`hihat_1~4`、`kick_left/right`、`snare_left/right`、`drop`）の解析と、`beat` トラックに基づく BPM 復元
- `#BMSEDITER_PROFILE deflate`（`16, 11, 12, 13, 14` チャンネル、`#WAV01~09` 単ノーツ、`#WAV0A~0P` ホールドのペア）形式の `.bms` へ変換
- フォルダごとの抽出：全難易度の `.bms` + `music.ogg`（Fmod5Sharp によるロスレス変換）+ `cover.png`

## 技術スタック
- `.NET 10.0`
- `Avalonia 12.2.1`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## ビルドと実行
```powershell
dotnet build DeflateBmsViewer.csproj -c Release
dotnet run --project DeflateBmsViewer.csproj -c Release
```
