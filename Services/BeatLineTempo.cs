using DeflateBmsViewer.Models;

namespace DeflateBmsViewer.Services;

/// <summary>
/// 게임 화면의 가로줄(beat 트랙)에서 BPM 구간을 되살린다. 대부분의 곡은 mTempoSections가 기본값 그대로라
/// 실제 BPM은 여기에만 있다. Rust판 beat_line_tempo.rs와 같은 규칙이다.
/// </summary>
public static class BeatLineTempo
{
    private sealed record Run(int StartSample, int Count, double Interval);

    /// <summary>줄이 모자라면 null. MainBpm은 가장 긴 구간의 BPM(화면·헤더 표시용)이다.</summary>
    public static (double MainBpm, List<BpmEvent> Events)? Infer(IEnumerable<int> lineSamples, int sampleRate)
    {
        if (sampleRate <= 0)
            return null;

        // 겹쳐 찍힌 줄은 하나로 본다. 1ms 안쪽에서 시작하면 0에서 시작한 것으로 본다.
        var lines = new List<int>();
        foreach (int s in lineSamples.Order())
        {
            if (s >= 0 && (lines.Count == 0 || s - lines[^1] > sampleRate / 20))
                lines.Add(s <= sampleRate / 1000 ? 0 : s);
        }
        if (lines.Count < 4)
            return null;

        var main = SplitRuns(lines, 0, sampleRate).MaxBy(r => r.Count);
        if (main == null || !double.IsFinite(main.Interval) || main.Interval <= 0)
            return null;
        double beatsPerLine = 1.0;
        double mainBpm = 60.0 * sampleRate / main.Interval;
        if (!double.IsFinite(mainBpm) || mainBpm <= 0)
            return null;
        while (mainBpm < 65.0) { mainBpm *= 2.0; beatsPerLine *= 2.0; }
        while (mainBpm > 260.0) { mainBpm /= 2.0; beatsPerLine /= 2.0; }
        mainBpm = Snap(mainBpm);

        var events = new List<BpmEvent>();
        double measure = 0.0;
        int first = 0;
        if (lines[0] > 0)
        {
            // 0마디는 음원 시작에 둔 채(모드는 오프셋을 읽지 않는다) 첫머리 BPM만 조절해 가로줄을 마디 선에 맞춘다
            double measureSamples = 240.0 * sampleRate / mainBpm;
            while (first < lines.Count && (lines[first] < measureSamples / 2.0 || first * beatsPerLine % 4.0 != 0.0))
                first++;
            if (first == lines.Count)
                return null;
            measure = Math.Max(1.0, Math.Round(lines[first] / measureSamples));
            double leadSpb = lines[first] / (measure * 4.0);
            double leadBpm = 60.0 * sampleRate / leadSpb;
            if (!double.IsFinite(leadSpb) || leadSpb <= 0 || !double.IsFinite(leadBpm) || leadBpm <= 0)
                return null;
            events.Add(new BpmEvent(0, 0, leadBpm, 0, leadSpb));
        }

        foreach (var run in SplitRuns(lines, first, sampleRate))
        {
            if (!double.IsFinite(run.Interval) || run.Interval <= 0)
                continue;
            // 줄이 빠지거나(배수 간격) 1~2ms 흔들린 것은 템포 변화가 아니다. 노트는 원래 박자를 그대로 따른다
            double ratio = run.Interval / main.Interval;
            double step = ratio >= 1.0 ? Math.Round(ratio) : 1.0 / Math.Round(1.0 / ratio);
            bool sameTempo = Math.Abs(run.Interval - step * main.Interval) * run.Count <= sampleRate / 500.0;
            double beats = sameTempo ? beatsPerLine * step : beatsPerLine;
            double bpm = sameTempo ? mainBpm : Snap(60.0 * sampleRate * beats / run.Interval);
            if (!double.IsFinite(bpm) || bpm <= 0)
                continue;
            if (events.Count == 0 || events[^1].Bpm != bpm)
                events.Add(new BpmEvent(run.StartSample / (double)sampleRate, measure, bpm, run.StartSample, 60.0 * sampleRate / bpm));
            measure += beats * run.Count / 4.0;
        }
        return (mainBpm, events);
    }

    /// <summary>줄 간격이 1ms 안에서 같은 동안을 한 구간으로 묶는다.</summary>
    private static List<Run> SplitRuns(List<int> lines, int first, int sampleRate)
    {
        double tolerance = sampleRate / 1000.0 + 1.0;
        var runs = new List<Run>();
        for (int i = first; i + 1 < lines.Count; i++)
        {
            int interval = lines[i + 1] - lines[i];
            if (runs.Count > 0 && Math.Abs(runs[^1].Interval - interval) <= tolerance)
            {
                var last = runs[^1];
                runs[^1] = last with { Count = last.Count + 1, Interval = (lines[i + 1] - last.StartSample) / (last.Count + 1.0) };
            }
            else
            {
                runs.Add(new Run(lines[i], 1, interval));
            }
        }
        return runs;
    }

    /// <summary>줄 위치가 정수 샘플(일부 곡은 1ms)로 잘려 생긴 오차를 지운다. 게임 곡은 모두 정수 또는 .5 BPM이다.</summary>
    private static double Snap(double bpm)
    {
        if (!double.IsFinite(bpm) || bpm <= 0) return bpm;
        double snapped = Math.Round(bpm * 2.0) / 2.0;
        return Math.Abs(snapped / bpm - 1.0) < 5e-5 ? snapped : bpm;
    }
}
