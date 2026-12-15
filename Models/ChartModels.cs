namespace DeflateBmsViewer.Models;

public sealed record SongEntry(
    string Id,
    string Title,
    string BundlePath,
    IReadOnlyList<ChartSlot> Charts,
    long? CoverPathId = null,
    string? CoverContainerPath = null,
    long? AudioPathId = null,
    string? AudioContainerPath = null
)
{
    public string DisplayName => $"{Id} - {Title} ({Charts.Count}개 차트)";
}

public sealed record ChartSlot(
    string Name,
    string Difficulty,
    long KoreoPathId,
    string ContainerPath,
    IReadOnlyDictionary<string, long> SplitTrackPathIds
);

public sealed record BpmEvent(
    double TimeSec,
    double MeasureBeat,
    double Bpm,
    int StartSample,
    double SamplesPerBeat
);

public sealed record ParsedNote(
    double TimeSec,
    double EndTimeSec,
    double MeasureBeat,
    double EndMeasureBeat,
    int StartSample,
    int EndSample,
    string LaneName
)
{
    public bool IsHold => EndSample > StartSample && (EndTimeSec - TimeSec) > 0.15;
}

public sealed record ParsedChart(
    string SongId,
    string ChartName,
    int SampleRate,
    double InitialBpm,
    double DurationSec,
    IReadOnlyList<string> LaneNames,
    IReadOnlyList<ParsedNote> Notes,
    IReadOnlyList<BpmEvent> BpmEvents,
    string RawPreviewText
)
{
    public int TapCount => Notes.Count(n => !n.IsHold);
    public int HoldCount => Notes.Count(n => n.IsHold);
}
