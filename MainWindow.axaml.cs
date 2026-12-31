using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Hwa.Jackets;
using DeflateBmsViewer.Models;
using DeflateBmsViewer.Services;

namespace DeflateBmsViewer;

public partial class MainWindow : Window
{
    private sealed record CachedSongItem(SongEntry Song, SongRow Row, string SearchKey);

    private List<CachedSongItem> _allSongs = [];
    private List<SongEntry> _filteredSongs = [];
    private List<ChartSlot> _currentSlots = [];
    private SongEntry? _currentSong;
    private ParsedChart? _currentChart;
    private WriteableBitmap? _currentCoverBitmap;
    private WriteableBitmap? _activeExportCover;
    private string _currentBms = string.Empty;
    private string _currentWarning = string.Empty;
    // 늦게 끝난 이전 로드 결과가 현재 선택을 덮어쓰지 않도록 요청 세대 번호로 구분
    private int _scanGeneration;
    private int _songLoadGeneration;
    private int _chartLoadGeneration;
    private bool _exportBusy;
    private bool _closed;
    private readonly DispatcherTimer _searchTimer;

    public MainWindow()
    {
        InitializeComponent();
        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            if (!_closed) ApplyFilter();
        };
        var jackets = new JacketLoader("deflate"); // 곡 목록의 자켓을 읽는다.
        Closed += (_, _) => jackets.Dispose();
        InitGuide();
        Closed += (_, _) =>
        {
            _closed = true;
            _searchTimer.Stop();
            _scanGeneration++;
            _songLoadGeneration++;
            _chartLoadGeneration++;
            CoverImage.Source = null;
            ReplaceCoverBitmap(null);
            DeflateBundleService.UnloadSession();
        };
        PathBox.Text = DeflateBundleService.DefaultGamePath;
        _ = ScanAsync();
    }

    private void OnScanClicked(object? sender, RoutedEventArgs e) => _ = ScanAsync();

    private async Task ScanAsync()
    {
        if (_closed) return;
        _searchTimer.Stop();
        string root = PathBox.Text ?? string.Empty;
        StatusText.Text = "번들 인덱싱 중...";
        int scanGeneration = ++_scanGeneration;
        _songLoadGeneration++;
        _chartLoadGeneration++;
        SongList.ItemsSource = null;
        ChartCombo.ItemsSource = null;
        _currentSong = null;
        _currentChart = null;
        _currentSlots = [];
        CoverImage.Source = null;
        ReplaceCoverBitmap(null);
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        NoCoverText.IsVisible = true;
        SongTitleText.Text = "곡을 선택하세요";
        ChartInfoText.Text = "곡과 차트를 선택하면 커버와 BMS가 표시됩니다.";
        BmsPreviewBox.Text = string.Empty;
        RawPreviewBox.Text = string.Empty;
        UpdateExportButtons();

        try
        {
            var songs = await Task.Run(() => DeflateBundleService.ScanSongs(root));
            if (_closed || scanGeneration != _scanGeneration) return; // 그 사이 새 스캔이 시작되었거나 창이 닫힘
            _allSongs = songs.Select(s => new CachedSongItem(
                s,
                new SongRow(
                    s.ListTitle,
                    s.Artist,
                    (string.IsNullOrWhiteSpace(s.Level) ? $"채보 {s.Charts.Count}개" : $"Lv {s.Level}") + $"  ·  {s.Id}",
                    s.Jacket),
                BuildSearchKey(s.Id, s.Title, s.GameTitle, s.Artist))).ToList();
            ApplyFilter();
            StatusText.Text = $"{_allSongs.Count}곡 발견";
        }
        catch (Exception ex)
        {
            if (!_closed && scanGeneration == _scanGeneration)
                StatusText.Text = $"스캔 실패: {ex.Message}";
        }
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (_closed) return;
        if (string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            _searchTimer.Stop();
            ApplyFilter();
        }
        else
        {
            _searchTimer.Stop();
            _searchTimer.Start();
        }
    }

    private void ApplyFilter()
    {
        string q = NormalizeSearchKey(SearchBox.Text);
        var matched = string.IsNullOrEmpty(q)
            ? _allSongs
            : _allSongs.Where(item => item.SearchKey.Contains(q, StringComparison.Ordinal)).ToList();
        _filteredSongs = matched.Select(item => item.Song).ToList();
        SongList.ItemsSource = matched.Select(item => item.Row).ToList();
    }

    private static string NormalizeSearchKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string trimmed = value.Trim();
        string nfc = trimmed.IsNormalized(NormalizationForm.FormC) ? trimmed : trimmed.Normalize(NormalizationForm.FormC);
        return nfc.ToLowerInvariant();
    }

    private static string BuildSearchKey(params string?[] fields) =>
        string.Join('\n', fields.Where(f => !string.IsNullOrEmpty(f)).Select(f =>
            (f!.IsNormalized(NormalizationForm.FormC) ? f : f.Normalize(NormalizationForm.FormC)).ToLowerInvariant()));

    private async void OnSongSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (_closed) return;
        int idx = SongList.SelectedIndex;
        if (idx < 0 || idx >= _filteredSongs.Count) return;

        var song = _filteredSongs[idx];
        int generation = ++_songLoadGeneration;
        _chartLoadGeneration++;
        _currentSong = song;
        _currentChart = null;
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        _currentSlots = [];
        UpdateExportButtons();
        CoverImage.Source = null;
        ReplaceCoverBitmap(null);
        SongTitleText.Text = string.IsNullOrWhiteSpace(song.Artist)
            ? $"{song.Id} - {song.ListTitle}"
            : $"{song.Id} - {song.ListTitle} - {song.Artist}";
        ChartInfoText.Text = "차트를 불러오는 중...";
        BmsPreviewBox.Text = string.Empty;
        RawPreviewBox.Text = string.Empty;
        ChartCombo.ItemsSource = null;
        NoCoverText.IsVisible = true;

        try
        {
            var cover = await Task.Run(() => DeflateBundleService.LoadCoverBgra(song));
            if (_closed || generation != _songLoadGeneration) return; // 그 사이 다른 곡이 선택되거나 창이 닫힘
            if (cover is { } c)
            {
                var wb = new WriteableBitmap(
                    new PixelSize(c.Width, c.Height),
                    new Vector(96, 96),
                    PixelFormat.Bgra8888,
                    AlphaFormat.Unpremul);
                bool assigned = false;
                try
                {
                    using (var fb = wb.Lock())
                    {
                        int srcStride = c.Width * 4;
                        if (fb.RowBytes == srcStride)
                        {
                            Marshal.Copy(c.Bgra, 0, fb.Address, Math.Min(c.Bgra.Length, srcStride * c.Height));
                        }
                        else
                        {
                            int copyLen = Math.Min(srcStride, fb.RowBytes);
                            for (int y = 0; y < c.Height; y++)
                            {
                                int srcOffset = y * srcStride;
                                if (srcOffset + copyLen > c.Bgra.Length) break;
                                Marshal.Copy(c.Bgra, srcOffset, fb.Address + y * fb.RowBytes, copyLen);
                            }
                        }
                    }
                    ReplaceCoverBitmap(wb);
                    assigned = true;
                }
                finally
                {
                    if (!assigned)
                        wb.Dispose();
                }
                CoverImage.Source = wb;
                NoCoverText.IsVisible = false;
            }

            _currentSlots = song.Charts.ToList();
            ChartCombo.ItemsSource = _currentSlots.Select(s => $"[{s.Difficulty}] {s.Name}").ToList();
            if (_currentSlots.Count > 0)
                ChartCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            if (!_closed && generation == _songLoadGeneration)
                StatusText.Text = $"로드 실패: {ex.Message}";
        }
    }

    private async void OnChartSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (_closed) return;
        var song = _currentSong;
        int chartIdx = ChartCombo.SelectedIndex;
        if (song == null || chartIdx < 0 || chartIdx >= _currentSlots.Count) return;

        var slot = _currentSlots[chartIdx];
        int generation = ++_chartLoadGeneration;
        _currentChart = null;
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        ChartInfoText.Text = "차트를 불러오는 중...";
        BmsPreviewBox.Text = string.Empty;
        RawPreviewBox.Text = string.Empty;
        UpdateExportButtons();
        StatusText.Text = $"{song.Title} / {slot.Name} 읽는 중...";

        try
        {
            var (chart, export) = await Task.Run(() =>
            {
                var loaded = DeflateBundleService.LoadChart(song, slot);
                return (loaded, BmsExporter.Export(loaded, song.Title));
            });
            if (_closed || generation != _chartLoadGeneration) return; // 그 사이 다른 곡/차트가 선택되거나 창이 닫힘
            string bms = export.Text;
            _currentChart = chart;
            _currentBms = bms;
            _currentWarning = export.WarningText;

            ChartInfoText.Text =
                $"BPM {chart.InitialBpm:0.##}  |  노트 {chart.Notes.Count} (탭 {chart.TapCount}, 롱 {chart.HoldCount})  |  길이 {chart.DurationSec:0.0}초  |  레인 {chart.LaneNames.Count} ({chart.SampleRate}Hz)";
            BmsPreviewBox.Text = bms;
            RawPreviewBox.Text = chart.RawPreviewText;
            UpdateExportButtons();
            StatusText.Text = WithWarning("로드 완료", _currentWarning);
        }
        catch (Exception ex)
        {
            if (!_closed && generation == _chartLoadGeneration)
                StatusText.Text = $"차트 파싱 실패: {ex.Message}";
        }
    }

    private async void OnExportBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentChart == null || string.IsNullOrEmpty(_currentBms) || _exportBusy) return;
        var chart = _currentChart;
        string bms = _currentBms;
        string warning = _currentWarning;
        BeginExport();
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "BMS 파일 저장",
                SuggestedFileName = FileNameSanitizer.Sanitize($"{chart.SongId}_{chart.ChartName}", "chart") + ".bms",
                DefaultExtension = "bms",
            });
            if (file == null || _closed) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek)
                stream.SetLength(0);
            await using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
            await writer.WriteAsync(bms);
            if (!_closed)
                StatusText.Text = WithWarning($"저장됨: {file.Name}", warning);
        }
        catch (Exception ex)
        {
            if (!_closed)
                StatusText.Text = $"저장 실패: {ex.Message}";
        }
        finally
        {
            EndExport();
        }
    }

    private async void OnCopyBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentBms) || Clipboard == null || _exportBusy) return;
        string bms = _currentBms;
        BeginExport();
        try
        {
            await Clipboard.SetTextAsync(bms);
            if (!_closed)
                StatusText.Text = "BMS 텍스트를 클립보드에 복사했습니다.";
        }
        catch (Exception ex)
        {
            if (!_closed)
                StatusText.Text = $"복사 실패: {ex.Message}";
        }
        finally
        {
            EndExport();
        }
    }

    private async void OnExportPackageClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentSong == null || _currentSlots.Count == 0 || _exportBusy) return;

        var song = _currentSong;
        var slots = _currentSlots.ToList();
        var coverBmp = _currentCoverBitmap;
        _activeExportCover = coverBmp;
        BeginExport();
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "추출할 상위 폴더 선택",
                AllowMultiple = false
            });
            if (folders.Count == 0 || _closed) return;
            string? parentDir = folders[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(parentDir)) return;

            StatusText.Text = $"{song.Title} 추출 중 (ogg + 커버 + BMS)...";

            string safeFolder = FileNameSanitizer.Sanitize($"{song.Id}_{song.Title}", "song");
            string outDir = Path.Combine(parentDir, safeFolder);

            int bmsSaved = 0;
            int mergedNotes = 0;
            var warnings = new List<string>();
            bool audioSaved = false;
            bool coverSaved = false;
            await Task.Run(() =>
            {
                Directory.CreateDirectory(outDir);
                var audio = DeflateBundleService.ExtractAudioBytes(song);
                if (audio is { } a)
                {
                    string safeExt = FileNameSanitizer.Sanitize(a.Ext.TrimStart('.'), "ogg");
                    File.WriteAllBytes(Path.Combine(outDir, $"music.{safeExt}"), a.Bytes);
                    audioSaved = true;
                }

                if (coverBmp != null)
                {
                    using var ms = new MemoryStream();
                    coverBmp.Save(ms, new PngBitmapEncoderOptions());
                    File.WriteAllBytes(Path.Combine(outDir, "cover.png"), ms.ToArray());
                    coverSaved = true;
                }

                var usedNames = FileNameSanitizer.CreateNameSet();
                foreach (var slot in slots)
                {
                    var chart = DeflateBundleService.LoadChart(song, slot);
                    var export = BmsExporter.Export(chart, song.Title);
                    string fileName = FileNameSanitizer.MakeUniqueFileName(slot.Name, ".bms", usedNames, "chart");
                    File.WriteAllText(Path.Combine(outDir, fileName), export.Text, new System.Text.UTF8Encoding(false));
                    bmsSaved++;
                    mergedNotes += export.MergedNotes;
                    warnings.AddRange(export.Warnings);
                }
            });

            if (!_closed)
            {
                StatusText.Text = WithWarning(
                    $"추출 완료: {outDir} (BMS {bmsSaved}개, 오디오 {(audioSaved ? "O" : "X")}, 커버 {(coverSaved ? "O" : "X")})",
                    BmsExportResult.FormatWarnings(mergedNotes, warnings));
            }
        }
        catch (Exception ex)
        {
            if (!_closed)
                StatusText.Text = $"추출 실패: {ex.Message}";
        }
        finally
        {
            if (_activeExportCover != null && !ReferenceEquals(_activeExportCover, _currentCoverBitmap))
                _activeExportCover.Dispose();
            _activeExportCover = null;
            EndExport();
        }
    }

    private void ReplaceCoverBitmap(WriteableBitmap? next)
    {
        var previous = _currentCoverBitmap;
        _currentCoverBitmap = next;
        if (previous != null && !ReferenceEquals(previous, next) && !ReferenceEquals(previous, _activeExportCover))
            previous.Dispose();
    }

    private void BeginExport()
    {
        _exportBusy = true;
        UpdateExportButtons();
    }

    private void EndExport()
    {
        _exportBusy = false;
        UpdateExportButtons();
    }

    /// <summary>내보내기 중에는 버튼을 잠그고, 끝나면 현재 로드 상태에 맞춰 다시 켠다.</summary>
    private void UpdateExportButtons()
    {
        bool chartReady = !_exportBusy && _currentChart != null && !string.IsNullOrEmpty(_currentBms);
        ExportBmsBtn.IsEnabled = chartReady;
        CopyBmsBtn.IsEnabled = chartReady;
        ExportPkgBtn.IsEnabled = chartReady && _currentSong != null && _currentSlots.Count > 0;
    }

    private static string WithWarning(string message, string warning) =>
        string.IsNullOrEmpty(warning) ? message : $"{message} — 경고: {warning}";
}
