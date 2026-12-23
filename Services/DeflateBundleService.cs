using System.Buffers;
using System.Diagnostics;
using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;
using DeflateBmsViewer.Models;
using Fmod5Sharp;
using Hwa.Jackets;

namespace DeflateBmsViewer.Services;

public static class DeflateBundleService
{
    public const string DefaultGamePath = @"H:\steam\steamapps\common\DEFLATE";

    private static readonly object SessionLock = new();
    private static string? _loadedBundlePath;
    private static AssetsManager? _am;
    private static BundleFileInstance? _bunInst;
    private static AssetsFileInstance? _afileInst;

    private static readonly string[] KnownLanes =
    [
        "hihat_1", "hihat_2", "hihat_3", "hihat_4",
        "kick_left", "kick_right",
        "snare_left", "snare_right",
        "drop"
    ];

    private static (AssetsManager Am, BundleFileInstance Bun, AssetsFileInstance AFile) EnsureSession(string bundlePath)
    {
        lock (SessionLock)
        {
            if (_loadedBundlePath != null &&
                string.Equals(_loadedBundlePath, bundlePath, StringComparison.OrdinalIgnoreCase) &&
                _am != null && _bunInst != null && _afileInst != null)
            {
                return (_am, _bunInst, _afileInst);
            }

            _am?.UnloadAll(true);
            _am = null;
            _bunInst = null;
            _afileInst = null;
            _loadedBundlePath = null;

            var am = new AssetsManager();
            try
            {
                // 대용량 번들을 메모리에 통째로 풀지 않고 LZ4 청크 스트리밍으로 연다
                var bun = am.LoadBundleFile(bundlePath, unpackIfPacked: false)
                    ?? throw new InvalidOperationException($"번들 파일을 열 수 없습니다: {bundlePath}");
                var afile = am.LoadAssetsFileFromBundle(bun, 0, loadDeps: false)
                    ?? throw new InvalidOperationException($"번들에서 에셋 파일을 찾을 수 없습니다: {bundlePath}");

                _am = am;
                _bunInst = bun;
                _afileInst = afile;
                _loadedBundlePath = bundlePath;
                return (am, bun, afile);
            }
            catch
            {
                am.UnloadAll(true);
                throw;
            }
        }
    }

    public static void UnloadSession()
    {
        lock (SessionLock)
        {
            _am?.UnloadAll(true);
            _am = null;
            _bunInst = null;
            _afileInst = null;
            _loadedBundlePath = null;
        }
    }

    public static string? FindMainBundle(string gameRoot) =>
        FindCandidateBundles(gameRoot).FirstOrDefault();

    public static IReadOnlyList<string> FindCandidateBundles(string gameRoot)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
            return [];

        string aaDir = Path.Combine(gameRoot, "DEFLATE_Data", "StreamingAssets", "aa", "StandaloneWindows64");
        if (!Directory.Exists(aaDir))
            return [];

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        void AddPattern(string pattern)
        {
            var matches = Directory.GetFiles(aaDir, pattern)
                .Select(path => (Path: path, Length: new FileInfo(path).Length))
                .OrderByDescending(x => x.Length);
            foreach (var (path, _) in matches)
            {
                if (seen.Add(path))
                    result.Add(path);
            }
        }

        // Build 27472588+ 분할 번들(_track) 우선, 구형 단일 번들(all) 및 이름 변경 폴백
        AddPattern("defaultlocalgroup_assets__track_*.bundle");
        AddPattern("defaultlocalgroup_assets_all_*.bundle");
        AddPattern("*track*.bundle");
        AddPattern("*.bundle");
        return result;
    }

    public static IReadOnlyList<SongEntry> ScanSongs(string gameRoot)
    {
        var candidates = FindCandidateBundles(gameRoot);
        if (candidates.Count == 0) return [];

        Exception? lastError = null;
        foreach (var bundlePath in candidates)
        {
            try
            {
                var songs = DeflateTitles.Apply(ScanSongsFromBundle(bundlePath), gameRoot);
                if (songs.Count > 0)
                    return songs;
            }
            catch (Exception ex)
            {
                lastError = ex;
                Trace.TraceWarning($"[DeflateBundleService] ScanSongs failed for '{bundlePath}': {ex.Message}");
            }
        }
        if (lastError != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(lastError).Throw();
        return [];
    }

    private static IReadOnlyList<SongEntry> ScanSongsFromBundle(string bundlePath)
    {
        lock (SessionLock)
        {
            var (am, _, afile) = EnsureSession(bundlePath);

            // AssetBundle.m_Container에서 모든 Assets/_track/<ID>/... 에셋의 PathId를 O(N) 한 번에 수집
            var containerItems = ReadAssetBundleContainer(am, afile);

            var byTrack = new Dictionary<string, List<(string RelPath, long PathId)>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (containerPath, pathId) in containerItems)
            {
                const string prefix = "assets/_track/";
                if (!containerPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                string rest = containerPath[prefix.Length..];
                int slash = rest.IndexOf('/');
                if (slash <= 0) continue;

                string trackId = rest[..slash];
                string rel = rest[(slash + 1)..];
                if (trackId.StartsWith("_", StringComparison.Ordinal)) continue;

                if (!byTrack.TryGetValue(trackId, out var list))
                {
                    list = [];
                    byTrack[trackId] = list;
                }
                list.Add((rel, pathId));
            }

            var songs = new List<SongEntry>();
            foreach (var (trackId, items) in byTrack)
            {
                // 오디오 (.ogg/.wav/.mp3 중 clip이 아닌 본곡 우선)
                var audioCandidates = items
                    .Where(x => !x.RelPath.Contains('/') &&
                                (x.RelPath.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ||
                                 x.RelPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
                                 x.RelPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                var mainAudio = audioCandidates
                    .FirstOrDefault(x => !Path.GetFileNameWithoutExtension(x.RelPath)
                        .EndsWith("clip", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(mainAudio.RelPath) && audioCandidates.Count > 0)
                    mainAudio = audioCandidates[0];

                // 커버 (.jpg/.png)
                var coverCandidates = items
                    .Where(x => !x.RelPath.Contains('/') &&
                                (x.RelPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                 x.RelPath.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                                 x.RelPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(x => x.RelPath.Contains("cover", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(x => x.RelPath.Length)
                    .ToList();

                long? coverPathId = coverCandidates.Count > 0 ? coverCandidates[0].PathId : null;
                string? coverPath = coverCandidates.Count > 0 ? coverCandidates[0].RelPath : null;

                // 난이도별 Koreography 차트 (ez/*.asset, nm/*.asset, hd/*.asset 등)
                var diffGroups = new Dictionary<string, (long? MainPathId, string? MainRel, Dictionary<string, long> Splits)>(StringComparer.OrdinalIgnoreCase);
                foreach (var (rel, pathId) in items)
                {
                    if (!rel.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var parts = rel.Split('/');
                    if (parts.Length < 2) continue;

                    string diffDir = parts[0].ToLowerInvariant();
                    if (diffDir is not ("ez" or "nm" or "hd" or "ex" or "sp" or "normal" or "easy" or "hard"))
                        continue;

                    if (!diffGroups.TryGetValue(diffDir, out var grp))
                        grp = (null, null, new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase));

                    if (parts.Length == 2)
                    {
                        // e.g. ez/001_nowhere_ez.asset
                        grp.MainPathId = pathId;
                        grp.MainRel = rel;
                    }
                    else if (parts.Length >= 3 && parts[1].Equals("split", StringComparison.OrdinalIgnoreCase))
                    {
                        // e.g. ez/split/001_nowhere_ez_hihat_1.asset
                        string stem = Path.GetFileNameWithoutExtension(parts[^1]);
                        string? lane = MatchKnownLaneSuffix(stem);
                        if (lane != null)
                            grp.Splits[lane] = pathId;
                    }

                    diffGroups[diffDir] = grp;
                }

                var charts = new List<ChartSlot>();
                foreach (var diff in new[] { "ez", "easy", "nm", "normal", "hd", "hard", "ex", "sp" })
                {
                    if (!diffGroups.TryGetValue(diff, out var grp)) continue;
                    if (grp.MainPathId == null && grp.Splits.Count == 0) continue;

                    string chartName = grp.MainRel != null
                        ? Path.GetFileNameWithoutExtension(grp.MainRel)
                        : $"{trackId}_{diff}";

                    charts.Add(new ChartSlot(
                        chartName,
                        diff.ToUpperInvariant(),
                        grp.MainPathId ?? 0,
                        grp.MainRel ?? diff,
                        grp.Splits));
                }

                if (charts.Count == 0) continue;

                string title = DeriveTitle(trackId, mainAudio.RelPath);
                songs.Add(new SongEntry(
                    trackId,
                    title,
                    bundlePath,
                    charts,
                    coverPathId,
                    coverPath,
                    string.IsNullOrEmpty(mainAudio.RelPath) ? null : mainAudio.PathId,
                    string.IsNullOrEmpty(mainAudio.RelPath) ? null : mainAudio.RelPath));
            }

            songs.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
            return songs;
        }
    }

    private static List<(string Path, long PathId)> ReadAssetBundleContainer(AssetsManager am, AssetsFileInstance afile)
    {
        var result = new List<(string, long)>();
        foreach (var info in afile.file.GetAssetsOfType(AssetClassID.AssetBundle))
        {
            var bf = am.GetBaseField(afile, info);
            if (bf == null) continue;
            var container = bf["m_Container"]["Array"];
            if (container.IsDummy) continue;
            foreach (var entry in container.Children)
            {
                var firstField = entry["first"];
                var pathIdField = entry["second"]["asset"]["m_PathID"];
                if (firstField.IsDummy || pathIdField.IsDummy) continue;
                string? path = firstField.AsString;
                long pathId = pathIdField.AsLong;
                if (!string.IsNullOrEmpty(path) && pathId != 0)
                    result.Add((path, pathId));
            }
        }
        return result;
    }

    private static string? MatchKnownLaneSuffix(string stem)
    {
        foreach (var lane in KnownLanes)
        {
            if (stem.EndsWith("_" + lane, StringComparison.OrdinalIgnoreCase))
                return lane;
        }
        if (stem.EndsWith("_beat", StringComparison.OrdinalIgnoreCase))
            return "beat";
        return null;
    }

    private static string DeriveTitle(string trackId, string? audioRelPath)
    {
        if (string.IsNullOrEmpty(audioRelPath))
            return trackId;

        string stem = Path.GetFileNameWithoutExtension(audioRelPath);
        if (stem.StartsWith(trackId, StringComparison.OrdinalIgnoreCase))
        {
            string trimmed = stem[trackId.Length..].TrimStart('_', '-', ' ');
            if (!string.IsNullOrWhiteSpace(trimmed))
                return trimmed;
        }
        return stem;
    }

    public static ParsedChart LoadChart(SongEntry song, ChartSlot slot)
    {
        lock (SessionLock)
        {
            var (am, _, afile) = EnsureSession(song.BundlePath);

            int sampleRate = 44100;
            var bpmEvents = new List<BpmEvent>();
            var trackPathIds = new List<(string? HintLane, long PathId)>();
            var rawSb = new StringBuilder();
            rawSb.AppendLine($"Song: {song.Id} - {song.Title}");
            rawSb.AppendLine($"Chart: {slot.Name} ({slot.Difficulty})");

            // 1. Koreography 최상위 에셋 읽기
            if (slot.KoreoPathId != 0)
            {
                var koreoInfo = afile.file.GetAssetInfo(slot.KoreoPathId);
                if (koreoInfo != null)
                {
                    var kbf = am.GetBaseField(afile, koreoInfo);
                    if (kbf != null)
                    {
                        var srField = kbf["mSampleRate"];
                        if (!srField.IsDummy && srField.AsInt > 0)
                            sampleRate = srField.AsInt;

                        rawSb.AppendLine($"SampleRate: {sampleRate}");

                        // mTempoSections
                        var tempoArr = kbf["mTempoSections"]["Array"];
                        if (!tempoArr.IsDummy)
                        {
                            var rawSections = new List<(int StartSample, double SamplesPerBeat, int BeatsPerMeasure)>();
                            foreach (var ts in tempoArr.Children)
                            {
                                var startField = ts["startSample"];
                                var spbField = ts["samplesPerBeat"];
                                if (startField.IsDummy || spbField.IsDummy) continue;
                                int startSample = startField.AsInt;
                                double spb = spbField.AsDouble;
                                int bpmMeasure = ts["beatsPerMeasure"].IsDummy ? 4 : ts["beatsPerMeasure"].AsInt;
                                if (double.IsFinite(spb) && spb > 0)
                                    rawSections.Add((startSample, spb, bpmMeasure));
                            }
                            rawSections.Sort((a, b) => a.StartSample.CompareTo(b.StartSample));

                            double cumMeasure = 0.0;
                            for (int i = 0; i < rawSections.Count; i++)
                            {
                                var cur = rawSections[i];
                                if (i > 0)
                                {
                                    var prev = rawSections[i - 1];
                                    double deltaSamples = (double)cur.StartSample - prev.StartSample;
                                    cumMeasure += deltaSamples / (prev.SamplesPerBeat * 4.0);
                                }
                                double bpm = 60.0 * sampleRate / cur.SamplesPerBeat;
                                if (!double.IsFinite(bpm) || bpm <= 0) continue;
                                double timeSec = cur.StartSample / (double)sampleRate;
                                bpmEvents.Add(new BpmEvent(timeSec, cumMeasure, bpm, cur.StartSample, cur.SamplesPerBeat));
                                rawSb.AppendLine($"TempoSection[{i}]: sample={cur.StartSample}, spb={cur.SamplesPerBeat:0.###}, bpm={bpm:0.###}, measure={cumMeasure:0.###}");
                            }
                        }

                        // mTracks (Koreography 내부 참조)
                        var tracksArr = kbf["mTracks"]["Array"];
                        if (!tracksArr.IsDummy)
                        {
                            foreach (var ptr in tracksArr.Children)
                            {
                                long pid = ptr["m_PathID"].AsLong;
                                if (pid != 0)
                                    trackPathIds.Add((null, pid));
                            }
                        }
                    }
                }
            }

            if (bpmEvents.Count == 0)
                bpmEvents.Add(new BpmEvent(0, 0, 120.0, 0, sampleRate * 0.5));

            // mTracks가 비어 있으면 split 트랙 PathId 폴백
            if (trackPathIds.Count == 0)
            {
                foreach (var (lane, pid) in slot.SplitTrackPathIds)
                    trackPathIds.Add((lane, pid));
            }

            // 동일 트랙을 beat 탐색과 이벤트 읽기에서 두 번 역직렬화하지 않도록 로컬 캐시
            var trackCache = new Dictionary<long, AssetTypeValueField>();
            AssetTypeValueField? GetTrackBaseField(long pid)
            {
                if (trackCache.TryGetValue(pid, out var cached))
                    return cached;
                var ti = afile.file.GetAssetInfo(pid);
                if (ti == null) return null;
                var tbf = am.GetBaseField(afile, ti);
                if (tbf != null)
                    trackCache[pid] = tbf;
                return tbf;
            }

            // 1-b. mTempoSections가 기본값(한 박 22050샘플, 44.1kHz에서 120 BPM)인 경우 beat 트랙에서 실제 BPM 복원
            double mainBpm = bpmEvents[0].Bpm;
            if (bpmEvents.Count == 1 && (Math.Abs(mainBpm - 120.0) < 0.01 || Math.Abs(bpmEvents[0].SamplesPerBeat - 22050.0) < 0.01))
            {
                long beatPid = 0;
                if (slot.SplitTrackPathIds.TryGetValue("beat", out var spBeat))
                    beatPid = spBeat;
                else
                {
                    foreach (var (_, pid) in trackPathIds)
                    {
                        var tbf = GetTrackBaseField(pid);
                        var evIdField = tbf?["mEventID"];
                        if (evIdField != null && !evIdField.IsDummy &&
                            string.Equals(evIdField.AsString, "beat", StringComparison.OrdinalIgnoreCase))
                        {
                            beatPid = pid;
                            break;
                        }
                    }
                }

                if (beatPid != 0)
                {
                    var bbf = GetTrackBaseField(beatPid);
                    var beatArr = bbf?["mEventList"]["Array"];
                    if (beatArr != null && !beatArr.IsDummy && beatArr.Children.Count >= 4)
                    {
                        var lines = beatArr.Children
                            .Where(e => !e["mStartSample"].IsDummy)
                            .Select(e => e["mStartSample"].AsInt);
                        if (BeatLineTempo.Infer(lines, sampleRate) is { } inferred)
                        {
                            mainBpm = inferred.MainBpm;
                            bpmEvents = inferred.Events;
                            rawSb.AppendLine($"Inferred BPM from beat track: {mainBpm:0.###} ({bpmEvents.Count} sections)");
                        }
                    }
                }
            }

            double SampleToMeasureBeat(int sample)
            {
                BpmEvent active = bpmEvents[0];
                for (int i = 1; i < bpmEvents.Count; i++)
                {
                    if (bpmEvents[i].StartSample <= sample)
                        active = bpmEvents[i];
                    else
                        break;
                }
                double deltaSamples = (double)sample - active.StartSample;
                return active.MeasureBeat + deltaSamples / (active.SamplesPerBeat * 4.0);
            }

            // 2. 각 KoreographyTrack 읽기
            var notes = new List<ParsedNote>();
            var usedLanes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (hintLane, pid) in trackPathIds)
            {
                var tbf = GetTrackBaseField(pid);
                if (tbf == null) continue;

                string eventId = tbf["mEventID"].IsDummy ? (hintLane ?? "") : tbf["mEventID"].AsString;
                if (string.IsNullOrWhiteSpace(eventId))
                    eventId = hintLane ?? "";

                var evArr = tbf["mEventList"]["Array"];
                int evCount = evArr.IsDummy ? 0 : evArr.Children.Count;
                rawSb.AppendLine($"Track '{eventId}' (PathID={pid}): {evCount} events");

                if (eventId.Equals("beat", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!KnownLanes.Contains(eventId, StringComparer.OrdinalIgnoreCase))
                    continue;

                usedLanes.Add(eventId);
                if (evArr.IsDummy) continue;

                foreach (var ev in evArr.Children)
                {
                    var startField = ev["mStartSample"];
                    if (startField.IsDummy) continue;
                    int startSample = startField.AsInt;
                    var endField = ev["mEndSample"];
                    int endSample = endField.IsDummy ? startSample : endField.AsInt;
                    if (endSample < startSample) endSample = startSample;

                    double startSec = startSample / (double)sampleRate;
                    double endSec = endSample / (double)sampleRate;
                    double startBeat = SampleToMeasureBeat(startSample);
                    double endBeat = SampleToMeasureBeat(endSample);

                    notes.Add(new ParsedNote(
                        startSec,
                        endSec,
                        startBeat,
                        endBeat,
                        startSample,
                        endSample,
                        eventId));
                }
            }

            notes.Sort((a, b) =>
            {
                int cmp = a.StartSample.CompareTo(b.StartSample);
                return cmp != 0 ? cmp : string.Compare(a.LaneName, b.LaneName, StringComparison.OrdinalIgnoreCase);
            });

            double durationSec = notes.Count > 0 ? notes.Max(n => Math.Max(n.TimeSec, n.EndTimeSec)) : 0.0;
            rawSb.AppendLine($"Total Notes: {notes.Count} (Tap={notes.Count(n => !n.IsHold)}, Hold={notes.Count(n => n.IsHold)}), Duration={durationSec:0.0}s");

            return new ParsedChart(
                song.Id,
                slot.Name,
                sampleRate,
                mainBpm,
                durationSec,
                usedLanes.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
                notes,
                bpmEvents,
                rawSb.ToString());
        }
    }

    public static (int Width, int Height, byte[] Bgra)? LoadCoverBgra(SongEntry song)
    {
        if (song.CoverPathId == null) return LoadGameJacket(song);

        lock (SessionLock)
        {
            try
            {
                var (am, _, afile) = EnsureSession(song.BundlePath);
                var info = afile.file.GetAssetInfo(song.CoverPathId.Value);
                if (info == null) return null;

                AssetTypeValueField? texBf = null;
                var typeId = (AssetClassID)info.TypeId;
                if (typeId == AssetClassID.Texture2D)
                {
                    texBf = am.GetBaseField(afile, info);
                }
                else if (typeId == AssetClassID.Sprite)
                {
                    var spriteBf = am.GetBaseField(afile, info);
                    var texPidField = spriteBf?["m_RD"]["texture"]["m_PathID"];
                    long texPathId = texPidField != null && !texPidField.IsDummy ? texPidField.AsLong : 0;
                    if (texPathId != 0)
                    {
                        var texInfo = afile.file.GetAssetInfo(texPathId);
                        if (texInfo != null)
                            texBf = am.GetBaseField(afile, texInfo);
                    }
                }

                if (texBf == null) return null;
                var tex = TextureFile.ReadTextureFile(texBf);
                if (!IsValidCoverDimensions(tex.m_Width, tex.m_Height, -1) ||
                    tex.m_StreamData.offset > long.MaxValue ||
                    tex.m_StreamData.size > MaxResourceBytes)
                    return null;

                byte[] rawTex = tex.FillPictureData(afile);
                if (rawTex == null || rawTex.Length == 0)
                    return null;

                byte[] bgra = tex.DecodeTextureRaw(rawTex, useBgra: true);
                if (bgra == null || !IsValidCoverDimensions(tex.m_Width, tex.m_Height, bgra.Length))
                    return null;

                int w = tex.m_Width;
                int h = tex.m_Height;
                int stride = w * 4;
                // 전체 크기 버퍼를 이중 할당하지 않도록 행 단위 버퍼만 빌려 제자리에서 상하 반전한다
                byte[] rowBuf = ArrayPool<byte>.Shared.Rent(stride);
                try
                {
                    int half = h / 2;
                    for (int y = 0; y < half; y++)
                    {
                        int topOffset = y * stride;
                        int bottomOffset = (h - 1 - y) * stride;
                        Buffer.BlockCopy(bgra, topOffset, rowBuf, 0, stride);
                        Buffer.BlockCopy(bgra, bottomOffset, bgra, topOffset, stride);
                        Buffer.BlockCopy(rowBuf, 0, bgra, bottomOffset, stride);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(rowBuf);
                }
                return (w, h, bgra);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"[DeflateBundleService] LoadCoverBgra failed for {song.Id}: {ex.Message}");
                return null;
            }
        }
    }

    /// <summary>채보 번들에 커버가 없는 곡은 게임이 화면에 쓰는 자켓을 커버로 쓴다.</summary>
    private static (int Width, int Height, byte[] Bgra)? LoadGameJacket(SongEntry song)
    {
        if (song.Jacket == null) return null;
        try
        {
            using var file = new UnityAssetFile(song.Jacket.File);
            return file.Read(song.Jacket.Asset) is { } p ? (p.Width, p.Height, p.Bgra) : null;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[DeflateBundleService] 게임 자켓을 읽지 못했습니다 ({song.Id}): {ex.Message}");
            return null;
        }
    }

    public static (byte[] Bytes, string Ext)? ExtractAudioBytes(SongEntry song)
    {
        if (song.AudioPathId == null) return null;

        lock (SessionLock)
        {
            try
            {
                var (am, bun, afile) = EnsureSession(song.BundlePath);
                var info = afile.file.GetAssetInfo(song.AudioPathId.Value);
                if (info == null) return null;

                var bf = am.GetBaseField(afile, info);
                if (bf == null) return null;

                byte[]? fsbBytes = ReadAudioClipResourceBytes(bun, bf);
                if (fsbBytes == null || fsbBytes.Length == 0) return null;

                if (FsbLoader.TryLoadFsbFromByteArray(fsbBytes, out var bank) &&
                    bank != null &&
                    bank.Samples.Count > 0 &&
                    bank.Samples[0].RebuildAsStandardFileFormat(out byte[]? audio, out string? ext) &&
                    audio != null &&
                    !string.IsNullOrEmpty(ext))
                {
                    return (audio, ext);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"[DeflateBundleService] ExtractAudioBytes failed for {song.Id}: {ex.Message}");
                return null;
            }
        }
        return null;
    }

    /// <summary>
    /// 오디오 클립·텍스처 같은 리소스 한 개의 최대 크기. 뷰어 7종이 같은 값을 쓴다.
    /// 정상 게임 데이터는 수십 MB 안쪽이고, 8K RGBA 텍스처(256MB)도 들어간다.
    /// </summary>
    public const long MaxResourceBytes = 512L * 1024 * 1024;

    private const int MaxCoverDimension = 16384;
    private const long MaxCoverBytes = 128L * 1024 * 1024;

    public static bool IsValidCoverDimensions(int width, int height, long bgraLength)
    {
        if (width <= 0 || height <= 0 || width > MaxCoverDimension || height > MaxCoverDimension)
            return false;
        long required = (long)width * height * 4;
        if (required > MaxCoverBytes || required > int.MaxValue)
            return false;
        return bgraLength < 0 || bgraLength >= required;
    }

    /// <summary>
    /// 번들 안 리소스 조각(디렉터리 엔트리 기준 offset/size)이 엔트리와 스트림 범위 안에 있고
    /// 상한 이하인지 확인한다. 손상된 값으로 음수 위치를 잡거나 거대한 버퍼를 할당하지 않게 한다.
    /// <paramref name="streamLength"/>가 음수면(길이를 모르는 스트림) 스트림 범위 검사는 건너뛴다.
    /// </summary>
    public static bool IsValidResourceSlice(long dirOffset, long dirSize, long offset, long size, long streamLength)
    {
        if (dirOffset < 0 || dirSize < 0 || offset < 0 || size <= 0)
            return false;
        if (size > MaxResourceBytes || size > int.MaxValue)
            return false;
        if (offset > dirSize || size > dirSize - offset)
            return false;
        if (dirOffset > long.MaxValue - offset)
            return false;
        if (streamLength >= 0)
        {
            if (dirOffset > streamLength || offset > streamLength - dirOffset)
                return false;
            if (size > streamLength - (dirOffset + offset))
                return false;
        }
        return true;
    }

    private static byte[]? ReadAudioClipResourceBytes(BundleFileInstance bunInst, AssetTypeValueField bf)
    {
        var res = bf["m_Resource"];
        if (!res.IsDummy)
        {
            string source = res["m_Source"].AsString;
            long offset = res["m_Offset"].AsLong;
            long size = res["m_Size"].AsLong;
            if (!string.IsNullOrEmpty(source) && size > 0)
            {
                string fileName = Path.GetFileName(source);
                if (string.IsNullOrEmpty(fileName)) return null;
                foreach (var dir in bunInst.file.BlockAndDirInfo.DirectoryInfos)
                {
                    if (dir.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase) ||
                        Path.GetFileName(dir.Name).Equals(fileName, StringComparison.OrdinalIgnoreCase))
                    {
                        var reader = bunInst.file.DataReader;
                        long streamLength = reader.BaseStream.CanSeek ? reader.BaseStream.Length : -1;
                        if (!IsValidResourceSlice(dir.Offset, dir.DecompressedSize, offset, size, streamLength))
                            return null;
                        reader.Position = dir.Offset + offset;
                        byte[] bytes = reader.ReadBytes((int)size);
                        return bytes.Length == (int)size ? bytes : null;
                    }
                }
            }
        }

        var rawData = bf["m_AudioData"]["Array"];
        if (rawData.IsDummy) return null;
        byte[]? audioData = rawData.AsByteArray;
        return audioData != null && audioData.Length > 0 && audioData.Length <= MaxResourceBytes ? audioData : null;
    }

    public static void RunInspectCli(string gameRoot, string songId)
    {
        var songs = ScanSongs(gameRoot);
        Console.WriteLine($"Scanned {songs.Count} songs.");
        var song = songs.FirstOrDefault(s => s.Id.Equals(songId, StringComparison.OrdinalIgnoreCase)) ?? songs.FirstOrDefault();
        if (song == null)
        {
            Console.WriteLine("No songs found.");
            return;
        }
        Console.WriteLine($"Song: {song.Id} | Title: {song.Title} | Charts: {song.Charts.Count} | Cover: {song.CoverContainerPath} | Audio: {song.AudioContainerPath}");
        lock (SessionLock)
        {
            var (am, _, afile) = EnsureSession(song.BundlePath);
            var slot = song.Charts[0];
            Console.WriteLine($"Inspecting Koreography PathID={slot.KoreoPathId} ({slot.ContainerPath})");
            var info = afile.file.GetAssetInfo(slot.KoreoPathId);
            if (info != null)
            {
                var bf = am.GetBaseField(afile, info);
                DumpFields(bf, 0, 4);
            }
            if (slot.SplitTrackPathIds.TryGetValue("hihat_1", out var hhPid))
            {
                Console.WriteLine($"Inspecting hihat_1 PathID={hhPid}");
                var tInfo = afile.file.GetAssetInfo(hhPid);
                if (tInfo != null)
                {
                    var tbf = am.GetBaseField(afile, tInfo);
                    var evArr = tbf["mEventList"]["Array"];
                    var spans = evArr.IsDummy
                        ? []
                        : evArr.Children
                            .Where(e => !e["mStartSample"].IsDummy && !e["mEndSample"].IsDummy)
                            .Select(e => (long)e["mEndSample"].AsInt - e["mStartSample"].AsInt)
                            .ToList();
                    if (spans.Count == 0)
                        Console.WriteLine("  hihat_1 count=0");
                    else
                        Console.WriteLine($"  hihat_1 count={spans.Count}, minSpan={spans.Min()}, maxSpan={spans.Max()}, distinctSpans={string.Join(", ", spans.GroupBy(x => x).OrderByDescending(g => g.Count()).Take(10).Select(g => $"{g.Key}({g.Count()}개)"))}");
                }
            }
        }
    }

    private static void DumpFields(AssetTypeValueField field, int depth, int maxDepth)
    {
        if (field == null || depth > maxDepth) return;
        string indent = new(' ', depth * 2);
        string val = field.Value != null ? $" = {field.Value.AsString}" : "";
        Console.WriteLine($"{indent}{field.FieldName} ({field.TypeName}){val} [children={field.Children.Count}]");
        int limit = Math.Min(field.Children.Count, 20);
        for (int i = 0; i < limit; i++)
            DumpFields(field.Children[i], depth + 1, maxDepth);
    }

    public static void RunVerifyCli(string gameRoot, string songId)
    {
        var songs = ScanSongs(gameRoot);
        Console.WriteLine($"Total songs: {songs.Count}");
        var song = songs.FirstOrDefault(s => s.Id.Equals(songId, StringComparison.OrdinalIgnoreCase)) ?? songs.FirstOrDefault();
        if (song == null)
        {
            Console.WriteLine("No songs found.");
            return;
        }

        Console.WriteLine($"Verifying: {song.Id} - {song.Title}");
        var cover = LoadCoverBgra(song);
        Console.WriteLine($"  Cover: {(cover is { } c ? $"{c.Width}x{c.Height} ({c.Bgra.Length:N0} B)" : "NONE")}");
        var audio = ExtractAudioBytes(song);
        Console.WriteLine($"  Audio: {(audio is { } a ? $"{a.Ext} ({a.Bytes.Length:N0} B)" : "NONE")}");

        foreach (var slot in song.Charts)
        {
            var chart = LoadChart(song, slot);
            string bms = BmsExporter.ToBms(chart, song.Title);
            int bmsLines = bms.Split('\n').Length;
            Console.WriteLine($"  Chart [{slot.Difficulty}] {slot.Name}: BPM={chart.InitialBpm:0.##}, Notes={chart.Notes.Count} (Tap={chart.TapCount}, Hold={chart.HoldCount}), Lanes={string.Join(",", chart.LaneNames)}, BMS={bmsLines} lines");
        }
    }
}
