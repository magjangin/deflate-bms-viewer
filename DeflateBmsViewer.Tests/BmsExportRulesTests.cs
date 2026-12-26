using System.Globalization;
using DeflateBmsViewer.Models;
using DeflateBmsViewer.Services;
using Xunit;

namespace DeflateBmsViewer.Tests;

public sealed class BmsExportRulesTests
{
    [Fact]
    public void Export_WritesFirstTempoSectionStartAsNegativeEditorOffset()
    {
        // 첫 템포 구간이 0.5초(22050샘플)에서 시작 → 0마디 = 오디오 0.5초
        var notes = new List<ParsedNote>
        {
            Tap(0.5, 0.0, "hihat_1"),
            Tap(1.5, 0.5, "hihat_2"),
        };
        var result = BmsExporter.Export(Chart(notes, new BpmEvent(0.5, 0.0, 120.0, 22050, 22050.0)));

        Assert.Contains("#BMSEDITER_OFFSET -500" + Environment.NewLine, result.Text);
        foreach (var n in notes)
            Assert.Equal(result.OffsetMs / 1000.0, BmsExporter.ChartSecondsAt(120.0, [], n.MeasureBeat) - n.TimeSec, 6);
    }

    [Fact]
    public void Export_OmitsOffsetWhenTempoStartsAtSampleZero()
    {
        var result = BmsExporter.Export(Chart([Tap(0.0, 0.0, "hihat_1")], new BpmEvent(0.0, 0.0, 120.0, 0, 22050.0)));
        Assert.DoesNotContain("#BMSEDITER_OFFSET", result.Text);
    }

    [Fact]
    public void Export_ShiftsNotesBeforeFirstTempoSection()
    {
        var notes = new List<ParsedNote> { Tap(0.0, -0.25, "hihat_1"), Tap(0.5, 0.0, "hihat_1") };
        var result = BmsExporter.Export(Chart(notes, new BpmEvent(0.5, 0.0, 120.0, 22050, 22050.0)));

        // 1마디(2초) 밀림 → 0마디 = 오디오 -1.5초
        Assert.Contains("#BMSEDITER_OFFSET 1500" + Environment.NewLine, result.Text);
        Assert.Equal(2, BmsTestReader.Events(result.Text, "16").Count);
    }

    [Fact]
    public void Export_KeepsHoldEndWhenNextHoldStartsOnSameTick()
    {
        var notes = new List<ParsedNote>
        {
            Hold(0.0, 1.0, 0.0, 0.5, "hihat_2"),
            Hold(1.0, 2.0, 0.5, 1.0, "hihat_2"),
        };
        var result = BmsExporter.Export(Chart(notes, new BpmEvent(0.0, 0.0, 120.0, 0, 22050.0)));
        var events = BmsTestReader.Events(result.Text, "11");

        Assert.Equal(0, result.MergedNotes);
        Assert.Equal(["0D", "0C", "0D", "0C"], events.Select(e => e.Code).ToArray());
        Assert.Empty(BmsTestReader.Events(result.Text, "21"));
    }

    [Fact]
    public void Export_PicksOneChannelPerHoldWhenTailCollides()
    {
        // hihat_2 홀드와 kick_left 홀드가 같은 순간에 끝남 → 두 번째 홀드는 머리·꼬리 모두 2P(21)로
        var notes = new List<ParsedNote>
        {
            Hold(0.0, 1.0, 0.0, 0.5, "hihat_2"),
            Hold(0.5, 1.0, 0.25, 0.5, "kick_left"),
        };
        var result = BmsExporter.Export(Chart(notes, new BpmEvent(0.0, 0.0, 120.0, 0, 22050.0)));

        Assert.Equal(["0D", "0C"], BmsTestReader.Events(result.Text, "11").Select(e => e.Code).ToArray());
        Assert.Equal(["0J", "0I"], BmsTestReader.Events(result.Text, "21").Select(e => e.Code).ToArray());
        Assert.Equal(0, result.MergedNotes);
    }

    [Fact]
    public void Export_ReportsWhenBothPrimaryAndSpareChannelsAreTaken()
    {
        var notes = new List<ParsedNote>
        {
            Tap(0.5, 0.25, "hihat_1"),
            Tap(0.5, 0.25, "snare_left"),
            Tap(0.5, 0.25, "hihat_1"),
        };
        var result = BmsExporter.Export(Chart(notes, new BpmEvent(0.0, 0.0, 120.0, 0, 22050.0)));

        Assert.Single(BmsTestReader.Events(result.Text, "16"));
        Assert.Single(BmsTestReader.Events(result.Text, "26"));
        Assert.Equal(1, result.MergedNotes);
        Assert.Contains("1개 노트가 겹쳐 합쳐졌습니다", result.WarningText);
    }

    [Theory]
    [InlineData("074_Song: Title?", "074_Song_ Title_")]
    [InlineData("trailing...", "trailing")]
    [InlineData("nul", "_nul")]
    [InlineData("", "fallback")]
    public void Sanitize_ProducesWindowsSafeNames(string input, string expected)
    {
        Assert.Equal(expected, FileNameSanitizer.Sanitize(input, "fallback"));
    }

    [Fact]
    public void MakeUniqueFileName_AppendsCounter()
    {
        var used = FileNameSanitizer.CreateNameSet();
        Assert.Equal("Hard.bms", FileNameSanitizer.MakeUniqueFileName("Hard", ".bms", used));
        Assert.Equal("Hard (2).bms", FileNameSanitizer.MakeUniqueFileName("Hard", ".bms", used));
    }

    [Fact]
    public void EventGrid_RejectsNonFiniteOrExcessiveBeats()
    {
        var grid = new BmsEventGrid();
        Assert.False(grid.PlaceTap(double.NaN, "16", "01"));
        Assert.False(grid.PlaceTap(double.PositiveInfinity, "16", "01"));
        Assert.False(grid.PlaceTap(2_000_000.0, "16", "01"));
        Assert.Equal(3, grid.MergedCount);
    }

    [Fact]
    public void Export_SanitizesTitleNewlinesAndSkipsInvalidBpmChanges()
    {
        var chart = new ParsedChart(
            SongId: "074",
            ChartName: "Hard\r\n#BPM 999",
            SampleRate: 44100,
            InitialBpm: double.NaN,
            DurationSec: 1.0,
            LaneNames: ["hihat_1"],
            Notes: [Tap(0.0, 0.0, "hihat_1")],
            BpmEvents:
            [
                new BpmEvent(0.0, 0.0, 120.0, 0, 22050.0),
                new BpmEvent(0.5, 0.25, double.NaN, 22050, 22050.0),
                new BpmEvent(1.0, 0.5, -60.0, 44100, 22050.0),
                new BpmEvent(1.5, 0.75, 150.0, 66150, 17640.0),
            ],
            RawPreviewText: "raw");

        var result = BmsExporter.Export(chart, "Line1\nLine2");
        Assert.Contains("#TITLE Line1 Line2 [Hard  #BPM 999]", result.Text);
        Assert.Contains("#BPM 120" + Environment.NewLine, result.Text);
        Assert.Contains("#BPM01 150" + Environment.NewLine, result.Text);
        Assert.DoesNotContain("#BPM02", result.Text);
    }

    [Fact]
    public void Export_NormalizesTinyInitialBpmAndNonFiniteOffsetAnchor()
    {
        var chart = new ParsedChart(
            SongId: "074",
            ChartName: "Hard",
            SampleRate: 44100,
            InitialBpm: 0.0001,
            DurationSec: 1.0,
            LaneNames: ["hihat_1"],
            Notes: [Tap(0.0, 0.0, "hihat_1")],
            BpmEvents: [new BpmEvent(double.NaN, 0.0, 0.0001, 0, 22050.0)],
            RawPreviewText: "raw");

        var result = BmsExporter.Export(chart);
        Assert.Contains("#BPM 120" + Environment.NewLine, result.Text);
        Assert.DoesNotContain("#BMSEDITER_OFFSET", result.Text);
        Assert.True(double.IsFinite(result.OffsetMs));
        Assert.Equal(0.0, result.OffsetMs);
    }

    [Theory]
    [InlineData("bad\u007fname", "bad_name")]
    [InlineData("CON.txt", "_CON.txt")]
    [InlineData("CONIN$", "_CONIN$")]
    [InlineData("conout$.bms", "_conout$.bms")]
    [InlineData("COM1 .bms", "_COM1 .bms")]
    public void Sanitize_HandlesDelAndReservedPrefixes(string input, string expected)
    {
        Assert.Equal(expected, FileNameSanitizer.Sanitize(input));
    }

    private static ParsedNote Tap(double sec, double beat, string lane) =>
        new(sec, sec, beat, beat, (int)(sec * 44100), (int)(sec * 44100), lane);

    private static ParsedNote Hold(double sec, double endSec, double beat, double endBeat, string lane) =>
        new(sec, endSec, beat, endBeat, (int)(sec * 44100), (int)(endSec * 44100), lane);

    private static ParsedChart Chart(IReadOnlyList<ParsedNote> notes, BpmEvent first) => new(
        SongId: "074", ChartName: "Hard", SampleRate: 44100, InitialBpm: first.Bpm, DurationSec: 2.0,
        LaneNames: ["hihat_1", "hihat_2", "kick_left", "snare_left"], Notes: notes, BpmEvents: [first], RawPreviewText: "raw");
}

internal static class BmsTestReader
{
    public static List<(double Beat, string Code)> Events(string bms, string channel)
    {
        var list = new List<(double Beat, string Code)>();
        foreach (var raw in bms.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length < 8 || line[0] != '#' || line[6] != ':' || line.Substring(4, 2) != channel) continue;
            if (!int.TryParse(line.AsSpan(1, 3), NumberStyles.None, CultureInfo.InvariantCulture, out int measure)) continue;
            string data = line[7..];
            int count = data.Length / 2;
            for (int i = 0; i < count; i++)
            {
                string code = data.Substring(i * 2, 2);
                if (code != "00")
                    list.Add((measure + (double)i / count, code));
            }
        }
        return list.OrderBy(e => e.Beat).ToList();
    }
}
