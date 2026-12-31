using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using DeflateBmsViewer.Models;

namespace DeflateBmsViewer.Services;

/// <summary>
/// 차트 하나를 번들에서 읽는다. <c>-rs</c>판 <c>bundle_service.rs</c>의 <c>load_chart</c>와 같은 순서다.
/// 번들 세션을 함께 쓰므로 <see cref="DeflateBundleService"/>의 잠금 안에서만 쓴다.
/// </summary>
internal sealed class ChartLoader(AssetsManager am, AssetsFileInstance afile, SongEntry song, ChartSlot slot)
{
    private const double SamplesPerBeatDefault = 22050.0;

    private readonly StringBuilder _preview = new();

    // 같은 트랙을 beat 탐색과 노트 읽기에서 두 번 역직렬화하지 않는다.
    private readonly Dictionary<long, AssetTypeValueField> _tracks = [];
    private readonly List<(string? HintLane, long PathId)> _trackIds = [];
    private List<BpmEvent> _bpmEvents = [];
    private int _sampleRate = 44100;

    public ParsedChart Load()
    {
        _preview.AppendLine($"Song: {song.Id} - {song.Title}");
        _preview.AppendLine($"Chart: {slot.Name} ({slot.Difficulty})");

        ReadKoreography();
        if (_bpmEvents.Count == 0)
            _bpmEvents.Add(new BpmEvent(0, 0, 120.0, 0, _sampleRate * 0.5));

        // mTracks가 비어 있으면 레인별로 나뉜 트랙을 쓴다
        if (_trackIds.Count == 0)
        {
            foreach (var (lane, pid) in slot.SplitTrackPathIds)
                _trackIds.Add((lane, pid));
        }

        double mainBpm = _bpmEvents[0].Bpm;
        if (IsDefaultTempo() && InferTempo() is { } inferred)
        {
            mainBpm = inferred.MainBpm;
            _bpmEvents = inferred.Events;
            _preview.AppendLine($"Inferred BPM from beat track: {mainBpm:0.###} ({_bpmEvents.Count} sections)");
        }

        var (notes, laneNames) = ReadNotes();
        double durationSec = notes.Count > 0 ? notes.Max(n => Math.Max(n.TimeSec, n.EndTimeSec)) : 0.0;
        int holds = notes.Count(n => n.IsHold);
        _preview.AppendLine($"Total Notes: {notes.Count} (Tap={notes.Count - holds}, Hold={holds}), Duration={durationSec:0.0}s");

        return new ParsedChart(
            song.Id, slot.Name, _sampleRate, mainBpm, durationSec, laneNames, notes, _bpmEvents, _preview.ToString());
    }

    private AssetTypeValueField? ReadAsset(long pathId)
    {
        var info = afile.file.GetAssetInfo(pathId);
        return info == null ? null : am.GetBaseField(afile, info);
    }

    private AssetTypeValueField? ReadTrack(long pathId)
    {
        if (_tracks.TryGetValue(pathId, out var cached))
            return cached;
        var track = ReadAsset(pathId);
        if (track != null)
            _tracks[pathId] = track;
        return track;
    }

    private void ReadKoreography()
    {
        if (slot.KoreoPathId == 0)
            return;

        if (ReadAsset(slot.KoreoPathId) is not { } koreo)
        {
            // 그대로 두면 노트가 하나도 없는 차트가 "완료"로 나간다
            if (slot.SplitTrackPathIds.Count == 0)
                throw new InvalidDataException($"Koreography 에셋(PathID={slot.KoreoPathId})을 읽지 못했습니다.");
            _preview.AppendLine($"Warning: Koreography asset could not be read (PathID={slot.KoreoPathId}), using split tracks");
            return;
        }

        var rate = koreo["mSampleRate"];
        if (!rate.IsDummy && rate.AsInt > 0)
            _sampleRate = rate.AsInt;
        _preview.AppendLine($"SampleRate: {_sampleRate}");

        var sections = koreo["mTempoSections"]["Array"];
        if (!sections.IsDummy)
            ReadTempoSections(sections);

        var tracks = koreo["mTracks"]["Array"];
        if (!tracks.IsDummy)
        {
            foreach (var pointer in tracks.Children)
            {
                long pathId = pointer["m_PathID"].AsLong;
                if (pathId != 0)
                    _trackIds.Add((null, pathId));
            }
        }
    }

    private void ReadTempoSections(AssetTypeValueField array)
    {
        var sections = new List<(int StartSample, double SamplesPerBeat)>();
        foreach (var section in array.Children)
        {
            var start = section["startSample"];
            var samplesPerBeat = section["samplesPerBeat"];
            if (start.IsDummy || samplesPerBeat.IsDummy)
                continue;
            if (double.IsFinite(samplesPerBeat.AsDouble) && samplesPerBeat.AsDouble > 0)
                sections.Add((start.AsInt, samplesPerBeat.AsDouble));
        }
        sections.Sort((a, b) => a.StartSample.CompareTo(b.StartSample));

        double measure = 0.0;
        for (int i = 0; i < sections.Count; i++)
        {
            var (startSample, samplesPerBeat) = sections[i];
            if (i > 0)
            {
                var prev = sections[i - 1];
                measure += ((double)startSample - prev.StartSample) / (prev.SamplesPerBeat * 4.0);
            }
            double bpm = 60.0 * _sampleRate / samplesPerBeat;
            if (!double.IsFinite(bpm) || bpm <= 0)
                continue;
            _bpmEvents.Add(new BpmEvent(startSample / (double)_sampleRate, measure, bpm, startSample, samplesPerBeat));
            _preview.AppendLine($"TempoSection[{i}]: sample={startSample}, spb={samplesPerBeat:0.###}, bpm={bpm:0.###}, measure={measure:0.###}");
        }
    }

    /// <summary>mTempoSections가 기본값(한 박 22050샘플, 44.1kHz에서 120 BPM) 하나뿐인지.</summary>
    private bool IsDefaultTempo() =>
        _bpmEvents.Count == 1 &&
        (Math.Abs(_bpmEvents[0].Bpm - 120.0) < 0.01 || Math.Abs(_bpmEvents[0].SamplesPerBeat - SamplesPerBeatDefault) < 0.01);

    /// <summary>beat 트랙의 박자선에서 실제 BPM을 되살린다.</summary>
    private (double MainBpm, List<BpmEvent> Events)? InferTempo()
    {
        long beatId = FindBeatTrackId();
        if (beatId == 0 || ReadTrack(beatId)?["mEventList"]["Array"] is not { IsDummy: false } events || events.Children.Count < 4)
            return null;

        var lines = events.Children
            .Where(e => !e["mStartSample"].IsDummy)
            .Select(e => e["mStartSample"].AsInt);
        return BeatLineTempo.Infer(lines, _sampleRate);
    }

    private long FindBeatTrackId()
    {
        if (slot.SplitTrackPathIds.TryGetValue("beat", out long splitId))
            return splitId;

        foreach (var (_, pathId) in _trackIds)
        {
            if (ReadTrack(pathId)?["mEventID"] is { IsDummy: false } eventId &&
                string.Equals(eventId.AsString, "beat", StringComparison.OrdinalIgnoreCase))
                return pathId;
        }
        return 0;
    }

    private double MeasureBeatOf(int sample)
    {
        var active = _bpmEvents[0];
        for (int i = 1; i < _bpmEvents.Count && _bpmEvents[i].StartSample <= sample; i++)
            active = _bpmEvents[i];
        return active.MeasureBeat + ((double)sample - active.StartSample) / (active.SamplesPerBeat * 4.0);
    }

    private (List<ParsedNote> Notes, List<string> LaneNames) ReadNotes()
    {
        var notes = new List<ParsedNote>();
        var usedLanes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (hintLane, pathId) in _trackIds)
        {
            if (ReadTrack(pathId) is not { } track)
            {
                _preview.AppendLine($"Warning: Track could not be read (PathID={pathId})");
                continue;
            }

            string lane = track["mEventID"].IsDummy ? "" : track["mEventID"].AsString;
            if (string.IsNullOrWhiteSpace(lane))
                lane = hintLane ?? "";

            var events = track["mEventList"]["Array"];
            _preview.AppendLine($"Track '{lane}' (PathID={pathId}): {(events.IsDummy ? 0 : events.Children.Count)} events");

            // beat 트랙과 판정에 쓰지 않는 트랙은 KnownLanes에 없다
            if (!DeflateBundleService.KnownLanes.Contains(lane, StringComparer.OrdinalIgnoreCase))
                continue;

            usedLanes.Add(lane);
            if (events.IsDummy)
                continue;
            foreach (var e in events.Children)
            {
                if (!e["mStartSample"].IsDummy)
                    notes.Add(ReadNote(e, lane));
            }
        }

        notes.Sort((a, b) =>
        {
            int cmp = a.StartSample.CompareTo(b.StartSample);
            return cmp != 0 ? cmp : string.Compare(a.LaneName, b.LaneName, StringComparison.OrdinalIgnoreCase);
        });
        return (notes, [.. usedLanes.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)]);
    }

    private ParsedNote ReadNote(AssetTypeValueField e, string lane)
    {
        int startSample = e["mStartSample"].AsInt;
        int endSample = e["mEndSample"].IsDummy ? startSample : Math.Max(startSample, e["mEndSample"].AsInt);
        return new ParsedNote(
            startSample / (double)_sampleRate,
            endSample / (double)_sampleRate,
            MeasureBeatOf(startSample),
            MeasureBeatOf(endSample),
            startSample,
            endSample,
            lane);
    }
}
