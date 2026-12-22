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

## BPM은 가로줄(beat 트랙)에서 읽는다 (2026-12-22 확인)

곡 대부분(355채보 중 346개)은 `mTempoSections`가 만들다 만 기본값(한 박 22050샘플)이라 진짜 BPM은 `beat` 트랙에만 있다. 구현은 `Services/BeatLineTempo.cs`.

- BPM은 줄 하나의 간격이 아니라 **구간 전체의 평균 간격**으로 구하고 정수·.5에 맞춘다. 줄 위치가 정수 샘플(일부 곡은 1ms)로 잘려 있어 간격 하나로 재면 220이 219.99로 나와 뒤로 갈수록 노트가 격자에서 벗어난다.
- 마디 선은 첫 가로줄에 맞춘다. 다만 **0마디는 음원 시작에 그대로 두고** 첫머리의 BPM만 조절한다. DEFLATE 모드의 BMS 파서는 `#BMSEDITER_OFFSET`을 읽지 않으므로, 오프셋으로 풀면 모드에서 노래와 어긋난다. 그래서 `#BPM`(대표 BPM)과 0마디의 08 채널 BPM이 다를 수 있다.
- 줄이 하나 빠졌거나(간격 두 배) 1~2ms 흔들린 것은 템포 변화가 아니다. 진짜로 템포가 변하는 곡은 004·088·118뿐이다.
- 48kHz 곡(028·075·078)의 기본값은 130.612 BPM으로 보인다. BPM이 아니라 한 박 22050샘플로 판정해야 한다.
- 효과(노트 239,170개): 1/192 격자에서 0.5ms 안에 놓이는 노트 55.4% → 93.8%, 4ms 넘게 벗어나는 노트 6,243 → 1,170개. 남은 것은 원래 격자 밖에 놓인 노트다. `019_ez`는 `beat` 트랙마저 기본값(120)이라 격자가 맞지 않는다(실제 110, 시각은 맞음).
- 이 날짜보다 먼저 뽑은 `.bms`도 시각은 최대 12ms 안에서 맞지만, 에디터에서 고치려면 다시 뽑는 편이 좋다.
- Rust판 `deflate-bms-viewer-rs`와 355채보 중 351개가 똑같이 나와야 한다(나머지 4개는 같은 칸에 겹친 노트를 푸는 방식 차이).
