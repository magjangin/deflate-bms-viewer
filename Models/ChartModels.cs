using Hwa.Jackets;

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

    /// <summary>게임의 곡 표에 있는 제목·아티스트·난이도. 표에 없으면 null이고 <see cref="Title"/>(음원 파일 이름)을 대신 보여 준다. BMS에는 쓰지 않는다.</summary>
    public string? GameTitle { get; init; }
    public string? Artist { get; init; }
    public string? Level { get; init; }
    /// <summary>자켓. 채보 번들에 커버가 없는 곡도 게임 화면용 자켓은 있다.</summary>
    public JacketRef? Jacket { get; init; }

    public string ListTitle => string.IsNullOrWhiteSpace(GameTitle) ? Title : GameTitle;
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
