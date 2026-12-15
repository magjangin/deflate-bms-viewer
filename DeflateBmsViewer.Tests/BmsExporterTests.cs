using DeflateBmsViewer.Models;
using DeflateBmsViewer.Services;
using Xunit;

namespace DeflateBmsViewer.Tests;

public sealed class BmsExporterTests
{
    [Fact]
    public void ParsedNote_IsHold_RequiresPositiveSampleSpanAndDurationOverThreshold()
    {
        var tap = new ParsedNote(1.0, 1.05, 0.5, 0.525, 44100, 46305, "Lane1");
        var hold = new ParsedNote(1.0, 1.5, 0.5, 0.75, 44100, 66150, "Lane1");

        Assert.False(tap.IsHold);
        Assert.True(hold.IsHold);
    }

    [Fact]
    public void ToBms_GeneratesValidHeaderAndNotes()
    {
        var notes = new List<ParsedNote>
        {
            new(0.0, 0.0, 0.0, 0.0, 0, 0, "hihat_1"),
            new(0.5, 1.0, 0.25, 0.5, 22050, 44100, "hihat_2")
        };
        var bpms = new List<BpmEvent>
        {
            new(0.0, 0.0, 120.0, 0, 22050.0)
        };
        var chart = new ParsedChart(
            SongId: "074",
            ChartName: "Hard",
            SampleRate: 44100,
            InitialBpm: 120.0,
            DurationSec: 2.0,
            LaneNames: ["hihat_1", "hihat_2"],
            Notes: notes,
            BpmEvents: bpms,
            RawPreviewText: "preview");

        Assert.Equal(1, chart.TapCount);
        Assert.Equal(1, chart.HoldCount);

        var bms = BmsExporter.ToBms(chart, "DEFLATE Test Song");
        Assert.Contains("#TITLE DEFLATE Test Song", bms);
        Assert.Contains("#BMSEDITER_PROFILE deflate", bms);
        Assert.Contains("#BPM 120", bms);
        Assert.Contains("#000", bms);
    }
}
