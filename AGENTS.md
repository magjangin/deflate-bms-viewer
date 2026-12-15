# deflate-bms-viewer (`AGENTS.md`)

**DEFLATE (`dizzylab.castor`, Steam App ID `3921360`)** 전용 독립 번들 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- **대상 게임:** DEFLATE 1.2 (Build `26402105`, Unity `2022.3.62f2`, IL2CPP x64), 기본 경로 `H:\steam\steamapps\common\DEFLATE`
- **번들 구조:** `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets_all_*.bundle` 단일 번들(약 1.08GB)을 `unpackIfPacked: false` LZ4 청크 스트리밍으로 1회만 열어 `AssetBundle.m_Container`의 `Assets/_track/<ID>/...` 에셋 119곡을 O(1) 인덱싱한다.
- **차트 파싱:** SonicBloom Koreography(`Koreography` + `KoreographyTrackBase` `mEventList`)에서 9개 레인(`hihat_1~4`, `kick_left/right`, `snare_left/right`, `drop`)을 읽고, `mTempoSections`가 기본값(120 BPM)인 경우 `beat` 트랙 박자선 간격으로 실제 BPM을 복원한다. 단타 노트에도 16분음표 길이(`~0.08초`)의 `EndSample`이 들어 있으므로 `0.15초` 초과 이벤트만 홀드 노트로 분류한다.
- **BMS 규격:** `#BMSEDITER_PROFILE deflate` (`16, 11, 12, 13, 14` 채널, 동일 틱 중첩 시 `26/21/22/23/24` 오버플로, `#WAV01~09` 단노트, `#WAV0A~0P` 홀드 쌍) 규격으로 `.bms`를 생성한다.
- **에셋 추출:** 폴더째 추출 시 전 난이도 `.bms`, `music.ogg`(Fmod5Sharp FSB5→OGG 무손실), `cover.png`를 함께 저장한다.

```powershell
dotnet build "H:\source\repos\deflate-bms-viewer\DeflateBmsViewer.csproj" -c Release
dotnet run --project "H:\source\repos\deflate-bms-viewer\DeflateBmsViewer.csproj" -c Release
dotnet "H:\source\repos\deflate-bms-viewer\bin\Release\net10.0\DeflateBmsViewer.dll" --verify "H:\steam\steamapps\common\DEFLATE" "074"
```
