using System.Globalization;
using System.Text;
using DeflateBmsViewer.Models;

namespace DeflateBmsViewer.Services;

/// <summary>
/// DEFLATE Koreography 파싱 결과를 #BMSEDITER_PROFILE deflate 규격(.bms)으로 변환한다.
/// - 채널: 16(1열: hihat_1/snare_left), 11(2열: hihat_2/kick_left), 12(3열: hihat_3/kick_right), 13(4열: hihat_4/snare_right), 14(drop)
/// - 키음: #WAV01~#WAV09 (단노트), #WAV0A~#WAV0P (홀드 끝/시작 쌍)
/// - #BMSEDITER_OFFSET: 0마디(첫 템포 구간 시작)가 오디오 시각 T0초에 놓이면 -T0*1000 ms를 기록한다
/// - 같은 채널·같은 칸 충돌은 덮어쓰지 않고 <see cref="BmsEventGrid"/>로 해소(2P 예비 채널 포함)하거나 병합 수를 보고한다
/// </summary>
public static class BmsExporter
{
    private const int MaxBpmTableSize = 255;
    private const double EditorOffsetLimitMs = 60000.0;

    public static string ToBms(ParsedChart chart, string? titleOverride = null) =>
        Export(chart, titleOverride).Text;

    public static BmsExportResult Export(ParsedChart chart, string? titleOverride = null)
    {
        double initialBpm = NormalizeBpm(chart.InitialBpm);
        string safeTitle = (titleOverride ?? chart.SongId).Replace("\r", " ").Replace("\n", " ");
        string safeChartName = chart.ChartName.Replace("\r", " ").Replace("\n", " ");

        var sb = new StringBuilder();
        sb.AppendLine("*---------------------- HEADER FIELD");
        sb.AppendLine("#PLAYER 1");
        sb.AppendLine($"#TITLE {safeTitle} [{safeChartName}]");
        sb.AppendLine("#SUBTITLE DEFLATE");
        sb.AppendLine($"#BPM {initialBpm.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine("#BMSEDITER_PROFILE deflate");

        var warnings = new List<string>();

        // BPM 변경 테이블 (#BPM01..): 출력 자릿수(0.###)와 같은 단위로 반올림해 부동소수 오차로 같은 BPM이 중복 등록되지 않게 한다
        var bpmIds = new Dictionary<double, string>();
        var emittedBpmChanges = new List<(double Beat, double Bpm)>();
        int droppedBpmChanges = 0;
        // 첫 구간 BPM이 #BPM과 같으면 헤더로 충분하다. 다르면(첫머리를 맞춘 곡) 0마디에도 적는다
        bool headerCoversFirst = chart.BpmEvents.Count > 0 && Math.Round(chart.BpmEvents[0].Bpm, 3) == initialBpm;
        foreach (var ev in chart.BpmEvents.Skip(headerCoversFirst ? 1 : 0))
        {
            if (!double.IsFinite(ev.Bpm) || ev.Bpm <= 0 || !double.IsFinite(ev.MeasureBeat))
                continue;
            double key = Math.Round(ev.Bpm, 3);
            if (key <= 0)
                continue;
            if (!bpmIds.ContainsKey(key))
            {
                if (bpmIds.Count >= MaxBpmTableSize)
                {
                    droppedBpmChanges++;
                    continue;
                }
                bpmIds[key] = (bpmIds.Count + 1).ToString("X2", CultureInfo.InvariantCulture);
            }
            // 같은 위치의 BPM 변경이 여러 개면 마지막 값만 유효
            if (emittedBpmChanges.Count > 0 && Math.Abs(emittedBpmChanges[^1].Beat - ev.MeasureBeat) < 1e-9)
                emittedBpmChanges[^1] = (ev.MeasureBeat, key);
            else
                emittedBpmChanges.Add((ev.MeasureBeat, key));
        }
        if (droppedBpmChanges > 0)
            warnings.Add($"BPM 종류가 {MaxBpmTableSize}개를 넘어 BPM 변경 {droppedBpmChanges}개를 출력하지 못했습니다");

        // 0마디보다 앞선 노트가 있으면 마디 단위로 뒤로 밀어 전부 담는다 (오프셋에 반영됨)
        double minBeat = 0.0;
        foreach (var n in chart.Notes)
        {
            if (double.IsFinite(n.MeasureBeat) && n.MeasureBeat < minBeat)
                minBeat = n.MeasureBeat;
        }
        foreach (var b in chart.BpmEvents)
        {
            if (double.IsFinite(b.MeasureBeat) && b.MeasureBeat < minBeat)
                minBeat = b.MeasureBeat;
        }
        double beatShift = minBeat < 0 ? Math.Ceiling(-minBeat) : 0.0;

        double? offsetMs = ComputeEditorOffsetMs(chart, emittedBpmChanges, beatShift);
        if (offsetMs is { } off && double.IsFinite(off))
        {
            if (Math.Abs(off) > EditorOffsetLimitMs)
            {
                warnings.Add($"오디오 오프셋 {off.ToString("0.#", CultureInfo.InvariantCulture)}ms가 에디터 한계(±60000ms)를 넘어 잘렸습니다");
                off = Math.Clamp(off, -EditorOffsetLimitMs, EditorOffsetLimitMs);
            }
            string offText = off.ToString("0.####", CultureInfo.InvariantCulture);
            if (Math.Abs(off) >= 0.0001 && offText != "0" && offText != "-0")
                sb.AppendLine($"#BMSEDITER_OFFSET {offText}");
        }

        // 단노트 (#WAV01 ~ #WAV09)
        sb.AppendLine("#WAV01 hihat_1.wav");
        sb.AppendLine("#WAV02 hihat_2.wav");
        sb.AppendLine("#WAV03 hihat_3.wav");
        sb.AppendLine("#WAV04 hihat_4.wav");
        sb.AppendLine("#WAV05 kick_left.wav");
        sb.AppendLine("#WAV06 kick_right.wav");
        sb.AppendLine("#WAV07 snare_left.wav");
        sb.AppendLine("#WAV08 snare_right.wav");
        sb.AppendLine("#WAV09 drop.wav");

        // 홀드 쌍 (#WAV0A ~ #WAV0P)
        sb.AppendLine("#WAV0A hihat_1 홀드 끝.wav");
        sb.AppendLine("#WAV0B hihat_1 홀드 시작.wav");
        sb.AppendLine("#WAV0C hihat_2 홀드 끝.wav");
        sb.AppendLine("#WAV0D hihat_2 홀드 시작.wav");
        sb.AppendLine("#WAV0E hihat_3 홀드 끝.wav");
        sb.AppendLine("#WAV0F hihat_3 홀드 시작.wav");
        sb.AppendLine("#WAV0G hihat_4 홀드 끝.wav");
        sb.AppendLine("#WAV0H hihat_4 홀드 시작.wav");
        sb.AppendLine("#WAV0I kick_left 홀드 끝.wav");
        sb.AppendLine("#WAV0J kick_left 홀드 시작.wav");
        sb.AppendLine("#WAV0K kick_right 홀드 끝.wav");
        sb.AppendLine("#WAV0L kick_right 홀드 시작.wav");
        sb.AppendLine("#WAV0M snare_left 홀드 끝.wav");
        sb.AppendLine("#WAV0N snare_left 홀드 시작.wav");
        sb.AppendLine("#WAV0O snare_right 홀드 끝.wav");
        sb.AppendLine("#WAV0P snare_right 홀드 시작.wav");

        foreach (var (bpm, id) in bpmIds.OrderBy(kv => kv.Value, StringComparer.Ordinal))
            sb.AppendLine($"#BPM{id} {bpm.ToString("0.###", CultureInfo.InvariantCulture)}");

        sb.AppendLine();
        sb.AppendLine("*---------------------- MAIN DATA FIELD");

        var grid = new BmsEventGrid();

        foreach (var (beat, bpm) in emittedBpmChanges)
            grid.PlaceTap(beat + beatShift, "08", bpmIds[bpm]);
        int bpmCollisions = grid.MergedCount;

        // 같은 1P 채널·같은 칸이 차 있으면(예: hihat + snare 동시타) 2P 채널(26/21/22/23/24)로 넘긴다.
        // 홀드는 시작·끝을 함께 검사해 채널을 한 번만 고르므로 한 홀드가 1P/2P로 갈라지지 않는다.
        foreach (var note in chart.Notes)
        {
            if (!TryMapLane(note.LaneName, out string ch1P, out string ch2P, out string tapCode, out string headCode, out string tailCode))
                continue;

            if (note.IsHold && !string.IsNullOrEmpty(headCode))
                grid.PlaceHold(note.MeasureBeat + beatShift, note.EndMeasureBeat + beatShift, ch1P, headCode, tailCode, ch2P);
            else
                grid.PlaceTap(note.MeasureBeat + beatShift, ch1P, tapCode, ch2P);
        }

        grid.AppendLines(sb);

        int mergedNotes = grid.MergedCount - bpmCollisions;
        if (bpmCollisions > 0)
            warnings.Add($"같은 위치의 BPM 변경 {bpmCollisions}개를 출력하지 못했습니다");

        return new BmsExportResult(sb.ToString(), mergedNotes, offsetMs ?? 0.0, warnings);
    }

    /// <summary>
    /// 출력한 #BPM / 마디 계산으로 구한 차트 시각과 파서가 계산한 오디오 시각(TimeSec)의 차이(ms).
    /// bms editer 규칙: 차트 시각 = 오디오 시각 + offset/1000.
    /// 기준점은 첫 BPM 이벤트(없으면 첫 노트)이며, 파서 모델이 일관되면 모든 노트에서 같은 값이 된다.
    /// </summary>
    public static double? ComputeEditorOffsetMs(ParsedChart chart, IReadOnlyList<(double Beat, double Bpm)> emittedBpmChanges, double beatShift)
    {
        double anchorBeat, anchorTimeSec;
        if (chart.BpmEvents.Count > 0)
        {
            anchorBeat = chart.BpmEvents[0].MeasureBeat;
            anchorTimeSec = chart.BpmEvents[0].TimeSec;
        }
        else if (chart.Notes.Count > 0)
        {
            anchorBeat = chart.Notes[0].MeasureBeat;
            anchorTimeSec = chart.Notes[0].TimeSec;
        }
        else
        {
            return null;
        }

        if (!double.IsFinite(anchorBeat) || !double.IsFinite(anchorTimeSec))
            return null;

        double initialBpm = NormalizeBpm(chart.InitialBpm);
        double chartSec = ChartSecondsAt(initialBpm, emittedBpmChanges, anchorBeat + beatShift, beatShift);
        return (chartSec - anchorTimeSec) * 1000.0;
    }

    private static double NormalizeBpm(double bpm)
    {
        if (!double.IsFinite(bpm) || bpm <= 0)
            return 120.0;
        double rounded = Math.Round(bpm, 3);
        return rounded > 0 ? rounded : 120.0;
    }

    /// <summary>#BPM과 마디(1.0 = 4/4 한 마디) 위치에 놓인 BPM 변경만으로 계산한 차트 시각(초).</summary>
    public static double ChartSecondsAt(double initialBpm, IReadOnlyList<(double Beat, double Bpm)> bpmChanges, double beat, double beatShift = 0.0)
    {
        if (!double.IsFinite(beat)) return 0.0;
        double sec = 0.0;
        double curBeat = 0.0;
        double bpm = double.IsFinite(initialBpm) && initialBpm > 0 ? initialBpm : 120.0;
        foreach (var (changeBeat, changeBpm) in bpmChanges.OrderBy(c => c.Beat))
        {
            if (!double.IsFinite(changeBeat)) continue;
            double b = Math.Max(0, changeBeat + beatShift);
            if (b >= beat) break;
            sec += (b - curBeat) * 240.0 / bpm;
            curBeat = b;
            if (double.IsFinite(changeBpm) && changeBpm > 0) bpm = changeBpm;
        }
        return sec + (beat - curBeat) * 240.0 / bpm;
    }

    private static bool TryMapLane(
        string laneName,
        out string ch1P,
        out string ch2P,
        out string tapCode,
        out string headCode,
        out string tailCode)
    {
        switch (laneName.Trim().ToLowerInvariant())
        {
            case "hihat_1":
                ch1P = "16"; ch2P = "26"; tapCode = "01"; headCode = "0B"; tailCode = "0A"; return true;
            case "hihat_2":
                ch1P = "11"; ch2P = "21"; tapCode = "02"; headCode = "0D"; tailCode = "0C"; return true;
            case "hihat_3":
                ch1P = "12"; ch2P = "22"; tapCode = "03"; headCode = "0F"; tailCode = "0E"; return true;
            case "hihat_4":
                ch1P = "13"; ch2P = "23"; tapCode = "04"; headCode = "0H"; tailCode = "0G"; return true;
            case "kick_left":
                ch1P = "11"; ch2P = "21"; tapCode = "05"; headCode = "0J"; tailCode = "0I"; return true;
            case "kick_right":
                ch1P = "12"; ch2P = "22"; tapCode = "06"; headCode = "0L"; tailCode = "0K"; return true;
            case "snare_left":
                ch1P = "16"; ch2P = "26"; tapCode = "07"; headCode = "0N"; tailCode = "0M"; return true;
            case "snare_right":
                ch1P = "13"; ch2P = "23"; tapCode = "08"; headCode = "0P"; tailCode = "0O"; return true;
            case "drop":
                ch1P = "14"; ch2P = "24"; tapCode = "09"; headCode = ""; tailCode = ""; return true;
            default:
                ch1P = ch2P = tapCode = headCode = tailCode = "";
                return false;
        }
    }
}

/// <summary>
/// BMS 출력 결과. <see cref="MergedNotes"/>는 같은 칸에 겹쳐 합쳐진 노트 수,
/// <see cref="Warnings"/>는 그 밖의 경고(BPM 테이블 초과 등).
/// </summary>
public sealed record BmsExportResult(
    string Text,
    int MergedNotes,
    double OffsetMs,
    IReadOnlyList<string> Warnings
)
{
    public string WarningText => FormatWarnings(MergedNotes, Warnings);

    public static string FormatWarnings(int mergedNotes, IEnumerable<string> warnings)
    {
        var parts = new List<string>();
        if (mergedNotes > 0)
            parts.Add($"{mergedNotes}개 노트가 겹쳐 합쳐졌습니다");
        parts.AddRange(warnings.Distinct());
        return string.Join(" / ", parts);
    }
}
