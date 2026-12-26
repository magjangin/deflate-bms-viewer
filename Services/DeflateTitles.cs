using System.Diagnostics;
using System.Text.RegularExpressions;
using DeflateBmsViewer.Models;
using Hwa.Jackets;

namespace DeflateBmsViewer.Services;

public sealed record TrackInfo(string TrackId, string Title, string Artist, string Level, int JacketFile, long JacketPathId);

/// <summary>
/// 곡마다 하나씩 있는 게임의 곡 정보(<c>data.unity3d</c>의 <c>level*</c> 안 MonoBehaviour)에서 제목·아티스트·난이도와 자켓을 읽는다.
/// 음원 파일 이름에서 얻는 제목보다 정확하고, 채보 번들(<c>_track</c>)에 커버가 없는 곡(120곡 중 33곡)도 자켓이 나온다.
/// </summary>
public static partial class DeflateTitles
{
    public static IReadOnlyList<SongEntry> Apply(IReadOnlyList<SongEntry> songs, string gameRoot)
    {
        string? path = Directory.Exists(gameRoot)
            ? Directory.EnumerateDirectories(gameRoot, "*_Data")
                .Select(d => Path.Combine(d, "data.unity3d"))
                .FirstOrDefault(File.Exists)
            : null;
        var tracks = path != null ? Load(path, songs.Count) : new Dictionary<string, (TrackInfo, string?)>();
        return songs.Select(song =>
        {
            var cover = song.CoverPathId is { } id ? new JacketRef(song.BundlePath, $"#{id}") : null;
            if (!tracks.TryGetValue(song.Id, out var found)) return song with { Jacket = cover };
            var (track, jacketFile) = found;
            return song with
            {
                GameTitle = track.Title,
                Artist = track.Artist,
                Level = track.Level,
                Jacket = cover ?? (jacketFile != null ? new JacketRef(path!, $"{jacketFile}#{track.JacketPathId}") : null),
            };
        }).ToList();
    }

    private static Dictionary<string, (TrackInfo Track, string? JacketFile)> Load(string path, int expected)
    {
        var tracks = new Dictionary<string, (TrackInfo, string?)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var file = new UnityAssetFile(path);
            foreach (string level in file.EntryNames.Where(n => n.StartsWith("level", StringComparison.Ordinal)).ToList())
            {
                foreach (var (_, data) in file.ReadBehaviours(level, maxBytes: 16 * 1024))
                {
                    if (TryParse(data) is not { } track) continue;
                    string? jacketFile = track.JacketFile == 0 ? level : file.ReferencedFile(level, track.JacketFile);
                    tracks.TryAdd(track.TrackId, (track, track.JacketPathId != 0 ? jacketFile : null));
                }
                if (tracks.Count >= expected) break; // 같은 정보가 화면마다 되풀이된다.
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[DeflateTitles] 곡 정보를 읽지 못했습니다: {ex.Message}"); // 음원 파일 이름으로 보여 준다.
        }
        return tracks;
    }

    /// <summary>
    /// 이름(비어 있음), 곡 고유 번호, 0 또는 1인 표시(119곡 중 49곡이 1), 앨범 번호, 제목, 정렬 글자, 아티스트, 앨범, 음반사, 채보, 그림, 자켓, 표시 글자(대개 비어 있음),
    /// 주소, 채보 경로와 난이도 3쌍 순서다. 곡 정보가 아니면 null.
    /// </summary>
    public static TrackInfo? TryParse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 48 || data[4] != 36 || data[8 + 8] != (byte)'-') return null; // 고유 번호는 36글자
        try
        {
            var r = new BehaviourReader(data);
            r.Text(); // m_Name
            r.Text(); // 고유 번호
            r.Skip(4); // 표시. 글자로 읽으면 1인 곡에서 뒤가 모두 어긋난다.
            r.Text(); // 앨범 번호
            string title = r.Text().Trim();
            r.Text(); // 정렬 글자
            string artist = r.Text().Trim();
            for (int i = 0; i < 4; i++) r.Text(); // 앨범, 음반사, 채보, 그림
            var (jacketFile, jacketId) = r.Pointer();
            r.Text(); // 표시 글자. "FUN"이나 다른 곡의 고유 번호가 든 곡이 3곡 있다.
            r.Text(); // 주소

            string? trackId = null;
            var levels = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                var chart = ChartPath().Match(r.Text());
                int level = r.Int();
                if (!chart.Success) continue;
                trackId ??= chart.Groups[1].Value;
                levels.Add(level);
            }
            return trackId == null || title.Length == 0
                ? null
                : new TrackInfo(trackId, title, artist, string.Join(" / ", levels), jacketFile, jacketId);
        }
        catch (InvalidDataException)
        {
            return null; // 모양이 비슷한 다른 자료
        }
    }

    [GeneratedRegex("^_track/([^/]+)/", RegexOptions.CultureInvariant)]
    private static partial Regex ChartPath();
}
