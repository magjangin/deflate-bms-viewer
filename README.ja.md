[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# deflate-bms-viewer

**DEFLATE (`dizzylab.castor`)** 専用のスタンドアロン・バンドル BMS ビューア & エクスポーターです。

## 主な機能
- 曲リスト：ゲーム画面のように左端にジャケットを表示し、曲名・アーティスト・難易度も並びます。曲名・アーティスト・IDで検索できます。
- `DEFLATE_Data\StreamingAssets\aa\StandaloneWindows64\defaultlocalgroup_assets__track_*.bundle`（旧型 `defaultlocalgroup_assets_all_*.bundle` フォールバック対応）から 119 曲の Koreography 譜面（`ez`/`nm`/`hd`）、オーディオ（`.ogg`）、カバー画像（`.jpg`/`.png`）を、ゲームを起動せずに直接スキャン・抽出
- `Koreography` / `KoreographyTrackBase`（`hihat_1~4`、`kick_left/right`、`snare_left/right`、`drop`）の解析と、`beat` トラックに基づく BPM 復元
- `#BMSEDITER_PROFILE deflate`（`16, 11, 12, 13, 14` チャンネル、`#WAV01~09` 単ノーツ、`#WAV0A~0P` ホールドのペア）形式の `.bms` へ変換
- フォルダごとの抽出：全難易度の `.bms` + `music.ogg`（Fmod5Sharp によるロスレス変換）+ `cover.png`

## 使い方のヒント
- ゲームフォルダーは **폴더 찾기…**（参照）で選ぶか、ウィンドウにドロップします。
- ショートカット: `Ctrl+F` 検索、`Ctrl+E` フォルダーごと抽出、`Ctrl+S` `.bms` 書き出し、`F5` 再スキャン

## BMS 出力ルール
- チャンネルとキー音コードは上記の `#BMSEDITER_PROFILE` 形式に従います。
- オーディオオフセット: 0 小節目は最初の `mTempoSections` 区間の開始サンプルで、それより前のノートは小節単位で後ろへずらし、その分をオフセットに反映します。`#BMSEDITER_OFFSET <ms>` は `#BMSEDITER_PROFILE` の直下に `0.####` 形式で書き、0 の場合は省略します（エディタの規則: 譜面時刻 = 音声時刻 + ms/1000、±60000ms 制限）。
- 衝突処理: 同じチャンネル・同じ位置（1 小節 768 分割）に重なったイベントは上書きしません。ホールド終端を優先し、直後のホールド始点/ノートは 1/768 小節後ろへずらし、丸めで重なった別時刻のイベントは時刻順に隣の位置へ置きます。同時刻のノートは 2P 予備チャンネル（`26/21/22/23/24`）へ回し、ホールドは始点・終端をまとめて確認して 1 つのチャンネル（1P または 2P）にのみ置きます。それでも置けない完全な同時ノートは 1 つにまとめられ、ステータスバーに「N個のノートが重なってまとめられました」という警告が表示されます。
- BPM テーブル: BPM 値は出力桁（小数第 3 位）で丸めて重複なく `#BPM01〜FF` に登録し、255 種類を超えると以降の変更は出力できず警告を表示します。
- ファイル名: バンドル/アセット名の Windows 禁止文字（`<>:"/\|?*`、制御文字）は `_` に置換し、末尾のドット・空白を削除、予約名（`CON`、`PRN`、`AUX`、`NUL`、`CONIN$`、`CONOUT$`、`COM1〜9`、`LPT1〜9`）には先頭に `_` を付けます。1 回のフォルダ抽出内で同名の場合は `名前 (2).bms` のように番号を付けます。

## 既知の制限
- 連続ホールド（終端と次の始点が同時刻）では、次の始点が 1/768 小節遅れて記録されます。
- `beat` トラックから BPM を読み取った曲は、小節 0 を音源 0 秒に置いたまま、最初の横線が小節線に重なるよう冒頭の小節の BPM だけを調整します。そのため `#BPM` と冒頭の BPM が異なることがあり、冒頭の小節内のノートは拍線から少しずれる場合があります（ノートのタイミングは保たれます）。
- 1P・2P 両方のチャンネルが埋まった同時ノートはまとめられ、警告が表示されます。

## 技術スタック
- `.NET 10.0`
- `Avalonia 12.2.2`
- `AssetsTools.NET 3.0.2`
- `Fmod5Sharp 3.0.1`

## ビルドと実行
```powershell
dotnet build DeflateBmsViewer.csproj -c Release
dotnet test DeflateBmsViewer.Tests/DeflateBmsViewer.Tests.csproj -c Release
dotnet run --project DeflateBmsViewer.csproj -c Release
```
