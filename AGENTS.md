# deflate-bms-viewer (`AGENTS.md`)

**DEFLATE (`dizzylab.castor`, Steam App ID `3921360`)** 전용 독립 번들 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- **대상 게임:** DEFLATE (Steam Build `27472588`, 구형 Build `26402105` 호환, Unity `2022.3.62f2`, IL2CPP x64), 기본 경로 `H:\steam\steamapps\common\DEFLATE`
- **번들 구조:** `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets__track_*.bundle`(Build `27472588+` 분할 번들, 약 938MB)을 최우선으로 열고, 구형 단일 번들(`defaultlocalgroup_assets_all_*.bundle`)·`*track*.bundle`·`*.bundle` 순으로 폴백한다(`unpackIfPacked: false` LZ4 청크 스트리밍, 119곡 `Assets/_track/<ID>/...` O(N) 인덱싱).
- **차트 파싱:** SonicBloom Koreography(`Koreography` + `KoreographyTrackBase` `mEventList`)에서 9개 레인(`hihat_1~4`, `kick_left/right`, `snare_left/right`, `drop`)을 읽고, `mTempoSections`가 기본값(120 BPM)인 경우 `beat` 트랙 박자선 간격으로 실제 BPM을 복원한다. 단타 노트에도 16분음표 길이(`~0.08초`)의 `EndSample`이 들어 있으므로 `0.15초` 초과 이벤트만 홀드 노트로 분류한다.
- **BMS 규격:** `#BMSEDITER_PROFILE deflate` (`16, 11, 12, 13, 14` 채널, 동일 틱 중첩 시 `26/21/22/23/24` 오버플로, `#WAV01~09` 단노트, `#WAV0A~0P` 홀드 쌍) 규격으로 `.bms`를 생성한다.
- **에셋 추출:** 폴더째 추출 시 전 난이도 `.bms`, `music.ogg`(Fmod5Sharp FSB5→OGG 무손실), `cover.png`를 함께 저장한다.
- **안전 가드:** 오디오 리소스 슬라이스(`IsValidResourceSlice`: 음수·빈 엔트리·오버플로·`MaxResourceBytes` 512MiB OOM 방지), 커버 텍스처 크기(`IsValidCoverDimensions`: 16384px·128MiB 상한 및 `ArrayPool` 제자리 상하 반전), 번들 스캔 폴백(손상·잠김 번들 건너뛰기), `BmsEventGrid` 비유한·초과 마디 차단, `BmsExporter` `#TITLE` 개행 제거·`NormalizeBpm`(소수 셋째 자리 반올림 후 `<= 0` 포함)·비유한 오프셋 앵커 차단, `FileNameSanitizer`(`char.IsControl` 및 예약어/확장자 정화), `WriteableBitmap`·`_scanGeneration`/`_songLoadGeneration`/`_chartLoadGeneration` 비동기 레이스 및 `AssetsManager` 세션 해제 가드를 적용했다.

```powershell
dotnet build "H:\source\repos\deflate-bms-viewer\DeflateBmsViewer.csproj" -c Release
dotnet test "H:\source\repos\deflate-bms-viewer\DeflateBmsViewer.Tests\DeflateBmsViewer.Tests.csproj" -c Release
dotnet run --project "H:\source\repos\deflate-bms-viewer\DeflateBmsViewer.csproj" -c Release
dotnet "H:\source\repos\deflate-bms-viewer\bin\Release\net10.0\DeflateBmsViewer.dll" --verify "H:\steam\steamapps\common\DEFLATE" "074"
```
