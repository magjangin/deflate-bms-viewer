[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# deflate-bms-viewer

**DEFLATE (`dizzylab.castor`)** 전용 독립 번들 BMS 뷰어 & 추출기입니다.

## 주요 기능
- `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets_all_*.bundle`에서 119곡의 Koreography 채보(`ez`/`nm`/`hd`), 오디오(`.ogg`), 커버 이미지(`.jpg`/`.png`)를 게임 실행 없이 직접 스캔·추출
- `Koreography` / `KoreographyTrackBase` (`hihat_1~4`, `kick_left/right`, `snare_left/right`, `drop`) 파싱 및 `beat` 트랙 기반 BPM 복원
- `#BMSEDITER_PROFILE deflate` (`16, 11, 12, 13, 14` 채널, `#WAV01~09` 단노트, `#WAV0A~0P` 홀드 쌍) 규격 `.bms` 변환
- 폴더째 추출: 전 난이도 `.bms` + `music.ogg` (Fmod5Sharp 무손실 변환) + `cover.png`

## 기술 스택
- `.NET 10.0`
- `Avalonia 12.2.1`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## 빌드 및 실행
```powershell
dotnet build DeflateBmsViewer.csproj -c Release
dotnet run --project DeflateBmsViewer.csproj -c Release
```
