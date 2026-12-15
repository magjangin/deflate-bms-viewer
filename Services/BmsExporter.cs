using System.Globalization;
using System.Text;
using DeflateBmsViewer.Models;

namespace DeflateBmsViewer.Services;

/// <summary>
/// DEFLATE Koreography 파싱 결과를 #BMSEDITER_PROFILE deflate 규격(.bms)으로 변환한다.
/// - 채널: 16(1열: hihat_1/snare_left), 11(2열: hihat_2/kick_left), 12(3열: hihat_3/kick_right), 13(4열: hihat_4/snare_right), 14(drop)
/// - 키음: #WAV01~#WAV09 (단노트), #WAV0A~#WAV0P (홀드 끝/시작 쌍)
/// </summary>
public static class BmsExporter
{
    private const int TicksPerMeasure = 192;

    public static string ToBms(ParsedChart chart, string? titleOverride = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("*---------------------- HEADER FIELD");
        sb.AppendLine("#PLAYER 1");
        sb.AppendLine($"#TITLE {titleOverride ?? chart.SongId} [{chart.ChartName}]");
        sb.AppendLine("#SUBTITLE DEFLATE");
        sb.AppendLine($"#BPM {chart.InitialBpm.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine("#BMSEDITER_PROFILE deflate");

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

        // 확장 BPM 테이블 (#BPM01..)
        var bpmIds = new Dictionary<double, string>();
        int nextBpmIdx = 1;
        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            double rounded = Math.Round(ev.Bpm, 3);
            if (bpmIds.ContainsKey(rounded)) continue;
            string id = nextBpmIdx.ToString("X2");
            bpmIds[rounded] = id;
            sb.AppendLine($"#BPM{id} {rounded.ToString("0.###", CultureInfo.InvariantCulture)}");
            nextBpmIdx++;
            if (nextBpmIdx > 255) break;
        }

        sb.AppendLine();
        sb.AppendLine("*---------------------- MAIN DATA FIELD");

        // 동일 마디/채널에 2개 이상 노트가 겹칠 때(예: hihat + snare 동시타) 2P 채널(26/21/22/23/24)로 오버플로 방지
        var eventsByMeasure = new SortedDictionary<(int Measure, string Channel), string[]>();

        void PlaceEvent(double beat, string primaryChannel, string code, string? overflowChannel = null)
        {
            if (beat < 0) beat = 0;
            int measure = (int)Math.Floor(beat);
            int tick = (int)Math.Round((beat - measure) * TicksPerMeasure);
            if (tick >= TicksPerMeasure)
            {
                measure++;
                tick -= TicksPerMeasure;
            }

            string channel = primaryChannel;
            var key = (measure, channel);
            if (eventsByMeasure.TryGetValue(key, out var existing) &&
                existing[tick] != "00" &&
                !string.IsNullOrEmpty(overflowChannel))
            {
                channel = overflowChannel;
                key = (measure, channel);
            }

            if (!eventsByMeasure.TryGetValue(key, out var arr))
            {
                arr = new string[TicksPerMeasure];
                Array.Fill(arr, "00");
                eventsByMeasure[key] = arr;
            }
            arr[tick] = code;
        }

        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            double rounded = Math.Round(ev.Bpm, 3);
            if (bpmIds.TryGetValue(rounded, out var id))
                PlaceEvent(ev.MeasureBeat, "08", id);
        }

        foreach (var note in chart.Notes)
        {
            if (!TryMapLane(note.LaneName, out string ch1P, out string ch2P, out string tapCode, out string headCode, out string tailCode))
                continue;

            if (note.IsHold && !string.IsNullOrEmpty(headCode))
            {
                PlaceEvent(note.MeasureBeat, ch1P, headCode, ch2P);
                PlaceEvent(note.EndMeasureBeat, ch1P, tailCode, ch2P);
            }
            else
            {
                PlaceEvent(note.MeasureBeat, ch1P, tapCode, ch2P);
            }
        }

        foreach (var ((measure, channel), arr) in eventsByMeasure)
        {
            int step = GcdAll(arr);
            sb.Append($"#{measure:D3}{channel}:");
            for (int i = 0; i < TicksPerMeasure; i += step)
                sb.Append(arr[i]);
            sb.AppendLine();
        }

        return sb.ToString();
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

    private static int GcdAll(string[] arr)
    {
        int g = TicksPerMeasure;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != "00")
                g = Gcd(g, i);
        }
        return Math.Max(1, g);
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }
}
