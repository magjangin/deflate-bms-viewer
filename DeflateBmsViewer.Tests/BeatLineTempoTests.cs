using DeflateBmsViewer.Models;
using DeflateBmsViewer.Services;
using Xunit;

namespace DeflateBmsViewer.Tests;

/// <summary>Rust판 beat_line_tempo.rs의 시험과 같은 값을 쓴다.</summary>
public sealed class BeatLineTempoTests
{
    private const int Rate = 44100;

    /// <summary>(줄 수, 한 줄의 샘플 수) 구간을 이어 붙이고 게임처럼 정수 샘플로 자른다.</summary>
    private static List<int> Lines(double start, params (int Count, double Step)[] parts)
    {
        double at = start;
        var result = new List<int> { (int)at };
        foreach (var (count, step) in parts)
        {
            for (int i = 0; i < count; i++)
                result.Add((int)((at += step) + 1e-6));
        }
        return result;
    }

    private static double Beat(double bpm) => 60.0 * Rate / bpm;

    private static (double Main, List<BpmEvent> Events) Infer(List<int> lines) => BeatLineTempo.Infer(lines, Rate)!.Value;

    [Fact]
    public void WholeTrackGivesTheExactBpm()
    {
        // 한 박 12027.27샘플: 간격 하나만 보면 220.005 BPM이 된다
        var (main, events) = Infer(Lines(0, (400, Beat(220))));
        Assert.Equal(220.0, main);
        Assert.Equal((0.0, 220.0), (Assert.Single(events).MeasureBeat, events[0].Bpm));
    }

    [Fact]
    public void LateFirstLineLandsOnAMeasureWithoutMovingMeasureZero()
    {
        // 첫 줄 19548샘플(한 마디 81415샘플의 1/4): 다음 마디의 줄까지를 첫 마디로 삼는다
        var (main, events) = Infer(Lines(19548, (200, Beat(130))));
        Assert.Equal(130.0, main);
        Assert.Equal(2, events.Count);
        Assert.Equal((0.0, 0.0), (events[0].TimeSec, events[0].MeasureBeat));
        Assert.Equal(104.83, events[0].Bpm, 2);
        Assert.Equal((1.0, 130.0, 100963), (events[1].MeasureBeat, events[1].Bpm, events[1].StartSample));
    }

    [Fact]
    public void LateFirstLineIsWrittenAsATempoChangeAndNotAsAnOffset()
    {
        var (main, events) = Infer(Lines(19548, (200, Beat(130))));
        int sample = events[1].StartSample + (int)(4 * Beat(130));
        var chart = new ParsedChart("015", "ez", Rate, main, 5.0, ["drop"],
            [new ParsedNote(sample / 44100.0, sample / 44100.0, 2.0, 2.0, sample, sample, "drop")], events, "");
        string bms = BmsExporter.ToBms(chart);
        Assert.Contains("#BPM 130" + Environment.NewLine, bms);
        Assert.DoesNotContain("#BMSEDITER_OFFSET", bms);
        Assert.Contains("#BPM01 104.8", bms);
        Assert.Contains("#00008:01", bms);
        Assert.Contains("#00108:02", bms);
        Assert.Contains("#00214:09", bms);
    }

    [Fact]
    public void TempoChangesBecomeSections()
    {
        // 004: 반 박마다 줄이 있고 220 → 218 → 220 BPM
        var (main, events) = Infer(Lines(0, (480, Beat(440)), (8, Beat(436)), (400, Beat(440))));
        Assert.Equal(220.0, main);
        Assert.Equal([(0.0, 220.0), (60.0, 218.0), (61.0, 220.0)], events.Select(e => (e.MeasureBeat, Math.Round(e.Bpm, 2))).ToArray());
    }

    [Fact]
    public void SkippedLinesAreNotATempoChange()
    {
        // 118: 가운데 48줄만 두 배 간격
        double quarter = Beat(544);
        var (main, events) = Infer(Lines(0, (1024, quarter), (48, quarter * 2), (286, quarter)));
        Assert.Equal(136.0, main);
        Assert.Equal((0.0, 136.0), (Assert.Single(events).MeasureBeat, events[0].Bpm));
    }

    [Fact]
    public void AMissingOrShakyLineKeepsTheTempo()
    {
        // 113: 한 줄이 빠져 간격이 두 배인 곳, 039: 한 줄이 1.4ms 늦은 곳
        double beat = Beat(87);
        var (main, events) = Infer(Lines(0, (100, beat), (1, beat * 2), (60, beat), (1, beat + 62), (100, beat)));
        Assert.Equal(87.0, main);
        Assert.Equal((0.0, 87.0), (Assert.Single(events).MeasureBeat, events[0].Bpm));
    }

    [Fact]
    public void TooFewLinesAreIgnored() => Assert.Null(BeatLineTempo.Infer([0, 22050, 22051, 44100], Rate));
}
