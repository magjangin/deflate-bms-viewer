[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# deflate-bms-viewer

**DEFLATE (`dizzylab.castor`)** 전용 독립 번들 BMS 뷰어 & 추출기입니다.

## 주요 기능
- 곡 목록: 게임 화면처럼 맨 왼쪽에 자켓이 보이고 곡 제목·아티스트·난이도로 보여 주며, 제목·아티스트·ID로 검색됩니다.
- `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets__track_*.bundle` (구형 `defaultlocalgroup_assets_all_*.bundle` 폴백 지원)에서 119곡의 Koreography 채보(`ez`/`nm`/`hd`), 오디오(`.ogg`), 커버 이미지(`.jpg`/`.png`)를 게임 실행 없이 직접 스캔·추출
- `Koreography` / `KoreographyTrackBase` (`hihat_1~4`, `kick_left/right`, `snare_left/right`, `drop`) 파싱 및 `beat` 트랙 기반 BPM 복원
- `#BMSEDITER_PROFILE deflate` (`16, 11, 12, 13, 14` 채널, `#WAV01~09` 단노트, `#WAV0A~0P` 홀드 쌍) 규격 `.bms` 변환
- 폴더째 추출: 전 난이도 `.bms` + `music.ogg` (Fmod5Sharp 무손실 변환) + `cover.png`

## 사용 팁
- 게임 폴더는 **폴더 찾기…**로 고르거나 창에 끌어다 놓으면 됩니다.
- 단축키: `Ctrl+F` 검색, `Ctrl+E` 폴더째 추출, `Ctrl+S` `.bms` 내보내기, `F5` 다시 스캔

## BMS 출력 규칙
- 채널·키음 코드는 위 `#BMSEDITER_PROFILE` 규격을 따릅니다.
- 오디오 오프셋: 0마디는 첫 `mTempoSections` 구간의 시작 샘플이며, 그보다 앞선 노트는 마디 단위로 밀어 담고 그만큼 오프셋에 반영합니다. `#BMSEDITER_OFFSET <ms>`는 `#BMSEDITER_PROFILE` 바로 아래에 `0.####` 형식으로 쓰며, 0이면 생략합니다 (에디터 규칙: 차트 시각 = 오디오 시각 + ms/1000, ±60000ms 제한).
- 충돌 처리: 같은 채널·같은 칸(한 마디 768분할)에 이벤트가 겹치면 덮어쓰지 않습니다. 홀드 끝이 우선이며 바로 이어지는 홀드 시작/노트는 1/768마디 뒤로 밀고, 서로 다른 시각이 반올림으로 겹친 경우 시각 순서대로 옆 칸에 놓습니다. 같은 순간의 동시 노트는 2P 예비 채널(`26/21/22/23/24`)로 넘기며, 홀드는 시작·끝을 함께 검사해 한 채널(1P 또는 2P)에만 놓습니다. 그래도 놓을 수 없는 진짜 동시 노트는 하나로 합쳐지고 상태 표시줄에 `N개 노트가 겹쳐 합쳐졌습니다` 경고가 표시됩니다.
- BPM 테이블: BPM 값은 출력 자릿수(소수 셋째 자리)로 반올림해 중복 없이 `#BPM01~FF`에 등록하며, 255종을 넘으면 이후 변경은 출력하지 못하고 경고를 표시합니다.
- 파일 이름: 번들/에셋 이름의 Windows 금지 문자(`<>:"/\|?*`, 제어 문자)는 `_`로 바꾸고 끝의 점·공백을 지우며, 예약어(`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1~9`, `LPT1~9`)는 앞에 `_`를 붙입니다. 한 번의 폴더째 추출 안에서 같은 이름은 `이름 (2).bms`처럼 번호를 붙입니다.

## 알려진 한계
- 연속 홀드(끝과 다음 시작이 같은 순간)는 다음 시작이 1/768마디 늦게 기록됩니다.
- `beat` 트랙에서 BPM을 읽은 곡은 마디 0을 음원 0초에 두고, 첫 마디의 BPM만 조절해 첫 가로줄이 마디 선에 오게 합니다. 그래서 `#BPM`과 첫 마디의 BPM이 다를 수 있고, 첫 마디 안의 노트는 박자선과 조금 어긋날 수 있습니다(노트 타이밍은 유지).
- 1P와 2P 채널이 모두 찬 동시 노트는 합쳐지고 경고가 표시됩니다.

## 기술 스택
- `.NET 10.0`
- `Avalonia 12.2.2`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## 빌드 및 실행
```powershell
dotnet build DeflateBmsViewer.csproj -c Release
dotnet test DeflateBmsViewer.Tests/DeflateBmsViewer.Tests.csproj -c Release
dotnet run --project DeflateBmsViewer.csproj -c Release
```
