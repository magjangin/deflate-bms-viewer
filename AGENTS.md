# deflate-bms-viewer (`AGENTS.md`)

**DEFLATE (`dizzylab.castor`, Steam App ID `3921360`)** 전용 독립 번들 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.2` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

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
- 닷넷판과 Rust판은 **아주 가까운 두 노트(1/768마디 안)** 를 놓는 방식이 다르다. 닷넷판은 같은 채널의 옆 칸으로 밀고, Rust판은 2P 예비 채널로 넘겨 위치를 지킨다. 설치된 355개 차트 중 `038_hd`·`048_nm` 두 개만 이 때문에 출력이 다르고 나머지는 같다.
- 마디 선은 첫 가로줄에 맞춘다. 다만 **0마디는 음원 시작에 그대로 두고** 첫머리의 BPM만 조절한다. DEFLATE 모드의 BMS 파서는 `#BMSEDITER_OFFSET`을 읽지 않으므로, 오프셋으로 풀면 모드에서 노래와 어긋난다. 그래서 `#BPM`(대표 BPM)과 0마디의 08 채널 BPM이 다를 수 있다.
- 줄이 하나 빠졌거나(간격 두 배) 1~2ms 흔들린 것은 템포 변화가 아니다. 진짜로 템포가 변하는 곡은 004·088·118뿐이다.
- 48kHz 곡(028·075·078)의 기본값은 130.612 BPM으로 보인다. BPM이 아니라 한 박 22050샘플로 판정해야 한다.
- 효과(노트 239,170개): 1/192 격자에서 0.5ms 안에 놓이는 노트 55.4% → 93.8%, 4ms 넘게 벗어나는 노트 6,243 → 1,170개. 남은 것은 원래 격자 밖에 놓인 노트였고, 768분할로 바꾸면서 해결했다(아래 "노트를 놓는 격자"). `019_ez`는 `beat` 트랙마저 기본값(120)이라 격자가 맞지 않는다(실제 110, 시각은 맞음).
- 이 날짜보다 먼저 뽑은 `.bms`도 시각은 최대 12ms 안에서 맞지만, 에디터에서 고치려면 다시 뽑는 편이 좋다.
- Rust판 `deflate-bms-viewer-rs`와 355채보 중 351개가 똑같이 나와야 한다(나머지 4개는 같은 칸에 겹친 노트를 푸는 방식 차이).

## 노트를 놓는 격자 (2026-12-23)

- 노트와 BPM 변경은 한 마디 **768분할**에 반올림해 놓고, 줄 길이는 최대공약수로 줄인다(`Services/BmsEventGrid.cs`의 `BasePos`). Rust판 `fine_tick`와 같은 규칙이며, 두 판을 함께 고친다.
- 예전에는 192분할에 먼저 반올림하고 칸이 겹칠 때만 768분할을 썼다. 그래서 5·7연음처럼 격자 밖에 놓인 노트가 최대 1/384마디(BPM 120에서 5.2ms) 어긋났다. **192분할로 되돌리지 말 것.**
- 전체 355개 채보를 모드 파서로 다시 읽은 비교: 3ms 넘게 어긋난 노트 2,775 → 2개(108개 채보 → 2개, 남은 것은 마디가 아주 느린 `088`의 1/768칸 반올림 3.6ms). **셋잇단·사람 손맛이 들어간 채보는 다시 뽑는 편이 좋다.**
- 두 판 비교(2026-12-23): 355개 채보 중 353개가 두 판에서 완전히 같다. `038_hd`·`048_nm`은 겹친 노트를 1P·2P 중 어느 쪽에 두느냐만 다르다.
- 테스트: `BmsEventGridPlacementTests` 포함 xUnit 63개 통과.

## 화면 모양 (2026-12-23)

- 시작 화면에 목록 안내(찾는 중·검색 결과 없음·곡 없음)와 미리보기 안내가 나온다. 안내·끌어다 놓기·단축키는 모두 `MainWindow.Guide.cs`에 있고, 곡을 읽고 내보내는 흐름(`MainWindow.axaml.cs`)은 건드리지 않는다. 뷰어 7곳이 같은 파일을 쓴다(이름공간과 목록 이름만 다름).
- 단축키: Ctrl+F 검색, Ctrl+E 폴더째 추출, Ctrl+S `.bms` 내보내기, F5 다시 스캔, 경로 칸에서 Enter.
- 스캔 중인지는 상태 문구가 `중...`으로 끝나는지로 판단한다. 문구를 바꿀 때 이 끝말을 지킨다.
- `Styles/Hwa.axaml`은 도구 31곳이 함께 쓰는 공통 모양이다(버튼·탭 크기, 카드, 순서 번호, 빈 목록 안내). **이 저장소에서만 고치지 말 것.** 이 도구에만 필요한 모양은 `App.axaml`이나 화면 파일에 둔다. 강조색과 바탕색은 `App.axaml`의 `FluentTheme.Palettes`에 있다.
- 빈 목록에는 다음에 할 일을 적는다(`StackPanel Classes="empty"`). 목록 항목 수 바인딩은 `IsVisible="{Binding !#목록이름.ItemCount}"`.
- 화면 확인은 Avalonia.Headless로 실제 앱을 창 없이 띄워 그림으로 뽑아서 했다(어두운 테마). 마우스로 직접 눌러 보는 실기는 하지 않았다.

## 곡 목록과 자켓 (2026-12-23)

- 왼쪽 목록은 리듬게임 곡 목록처럼 **맨 왼쪽에 자켓**이 온다. 자켓을 빼거나 글자만 있는 목록으로 되돌리지 말 것(사용자 요청).
- 자켓 출처: 채보 번들의 커버(`_track/<번호>/`)가 먼저고, 없으면 게임 곡 정보가 가리키는 `data.unity3d` 안의 자켓을 쓴다(`번들 안 파일#PathId`). 이 덕분에 전에 비어 있던 곡도 상세 화면 커버와 `cover.png`가 나온다. 119곡 모두 자켓이 있다.
- 제목 출처: `data.unity3d`의 `level*` 안에 곡마다 하나씩 있는 MonoBehaviour(형식 정보 없음, `DeflateTitles.TryParse`가 칸 순서대로 읽음). 같은 정보가 화면마다 되풀이되므로 곡을 다 찾으면 멈춘다. 곡 정보의 칸 순서는 이름, 고유 번호, **0/1 표시(글자 아님, 119곡 중 49곡이 1)**, 앨범 번호, 제목, 정렬 글자, 아티스트, 앨범, 음반사, 채보, 그림, 자켓, **표시 글자(3곡에만 있음)**, 주소, (채보 경로, 난이도) 3쌍이다. 앞의 두 칸을 잘못 읽어 49곡의 제목·난이도가 빠진 적이 있다. 닷넷판과 `-rs`판이 똑같이 틀려 서로 견주는 것으로는 드러나지 않았으니, 원본에서 `_track/<번호>/`를 세어 확인할 것.
- 화면에 보이는 제목·아티스트는 목록과 상세 제목에만 쓴다. BMS의 `#TITLE`과 추출 폴더 이름은 전과 같다.
- `Jackets/`와 `Styles/SongList.axaml`은 BMS 뷰어 8곳이 함께 쓰는 같은 파일이다. **한 곳만 고치지 말 것.** 게임마다 다른 것은 자켓 위치(`JacketRef`)와 제목을 정하는 부분뿐이다.
- 읽는 방식: 화면에 보이는 줄만 요청하고, 방금 보인 것부터 작업자 2개가 읽는다. 한 파일은 한 작업자만 연다. 번들은 풀지 않고 필요한 조각만 읽는다(`unpackIfPacked: false`).
- 줄인 그림(짧은 변 112px)은 `%LOCALAPPDATA%\hwa-bms-viewer\jackets\deflate`에 남아 다음 실행 때 바로 나온다. 게임 파일의 크기나 수정 시각이 바뀌면 새로 읽고, 4000장을 넘으면 오래된 것부터 지운다. 폴더를 통째로 지워도 된다.
- 자켓을 읽지 못하면 ♪ 칸으로 두고 목록·변환·추출은 그대로 돌아간다.
- 확인: 실제 게임 자료로 모든 곡의 자켓을 읽어 보고, 창 없이 띄운 앱에서 목록·선택·중간으로 바로 내리기를 그림으로 확인했다.


## UI/UX·생명주기 보강 (2026-12-31)

- 검색 디바운스(`DispatcherTimer` 120ms, 빈 검색어/지우기 즉시 반영) 및 한글 NFC 정규화(`FormC`) 검색 적용.
- `OnBrowseClicked` 중복 클릭 방지(`_browseBusy`)·창 종료 가드, 드롭 이벤트 창 종료 가드 추가.
- `OnExportPackageClicked`의 `cover.png` 디스크 쓰기를 UI 스레드에서 분리(UI 스레드 PNG 인코딩 → `Task.Run` 파일 저장).
- `Jackets/JacketLoader.cs`: `Dispose` 후 UI 스레드 `Post` 방지 및 `ToBitmap` 예외 시 해제·행 바이트 경계 보강(`pump-it-up-rise-bms-viewer`와 동기화).
- 기존 가상화(`Grid` `*` 행 + `ListBox`)·드래그 앤 드롭·`Styles/Hwa.axaml`·파서/내보내기 핵심 로직 유지.
