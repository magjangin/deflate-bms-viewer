using DeflateBmsViewer.Services;
using Xunit;

namespace DeflateBmsViewer.Tests;

public sealed class ResourceGuardTests
{
    private const long Mb = 1024 * 1024;

    [Fact]
    public void AcceptsSliceInsideEntryAndStream()
    {
        Assert.True(DeflateBundleService.IsValidResourceSlice(dirOffset: 100, dirSize: 1000, offset: 200, size: 300, streamLength: 2000));
        // 엔트리 끝에 딱 맞는 조각도 받는다.
        Assert.True(DeflateBundleService.IsValidResourceSlice(100, 1000, 700, 300, 1100));
    }

    [Fact]
    public void AcceptsLargeButRealisticResourceUpToTheSharedCap()
    {
        long cap = DeflateBundleService.MaxResourceBytes;
        Assert.Equal(512 * Mb, cap);
        Assert.True(DeflateBundleService.IsValidResourceSlice(0, cap, 0, cap, cap));
    }

    [Theory]
    [InlineData(-1, 1000, 0, 100, 2000)]          // 엔트리 위치 음수
    [InlineData(100, -1, 0, 100, 2000)]           // 엔트리 크기 음수
    [InlineData(100, 1000, -1, 100, 2000)]        // 조각 위치 음수
    [InlineData(100, 1000, 0, 0, 2000)]           // 크기 0
    [InlineData(100, 1000, 0, -50, 2000)]         // 크기 음수
    [InlineData(100, 1000, 900, 200, 2000)]       // 엔트리 끝을 넘음
    [InlineData(100, 0, 0, 1, 2000)]              // 빈 엔트리
    [InlineData(100, 1000, 0, 1000, 500)]         // 스트림 끝을 넘음
    [InlineData(3000, 1000, 0, 10, 2000)]         // 엔트리가 스트림 밖
    [InlineData(long.MaxValue - 10, 1000, 100, 10, long.MaxValue)] // 위치 합 오버플로
    public void RejectsCorruptSlices(long dirOffset, long dirSize, long offset, long size, long streamLength)
    {
        Assert.False(DeflateBundleService.IsValidResourceSlice(dirOffset, dirSize, offset, size, streamLength));
    }

    [Fact]
    public void RejectsResourceAboveTheCapBeforeAllocating()
    {
        long big = DeflateBundleService.MaxResourceBytes + 1;
        Assert.False(DeflateBundleService.IsValidResourceSlice(0, big * 2, 0, big, big * 2));
    }

    [Fact]
    public void SkipsStreamCheckWhenLengthIsUnknown()
    {
        Assert.True(DeflateBundleService.IsValidResourceSlice(100, 1000, 0, 500, streamLength: -1));
        Assert.False(DeflateBundleService.IsValidResourceSlice(100, 1000, 900, 500, streamLength: -1));
    }

    [Fact]
    public void IsValidCoverDimensions_ValidatesBoundsAndBufferSize()
    {
        Assert.True(DeflateBundleService.IsValidCoverDimensions(512, 512, -1));
        Assert.True(DeflateBundleService.IsValidCoverDimensions(512, 512, 512L * 512 * 4));
        Assert.False(DeflateBundleService.IsValidCoverDimensions(512, 512, 512L * 512 * 4 - 1));
        Assert.False(DeflateBundleService.IsValidCoverDimensions(0, 512, -1));
        Assert.False(DeflateBundleService.IsValidCoverDimensions(20000, 100, -1));
        Assert.False(DeflateBundleService.IsValidCoverDimensions(10000, 10000, -1)); // exceeds 128 MiB cap
    }

    [Fact]
    public void FindCandidateBundles_PrioritizesTrackBundleOverLargerStoreCatalog()
    {
        string root = Path.Combine(Path.GetTempPath(), "deflate_bms_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            string aaDir = Path.Combine(root, "DEFLATE_Data", "StreamingAssets", "aa", "StandaloneWindows64");
            Directory.CreateDirectory(aaDir);
            string storeBundle = Path.Combine(aaDir, "defaultlocalgroup_assets_storecatalog_abc.bundle");
            string trackBundle = Path.Combine(aaDir, "defaultlocalgroup_assets__track_def.bundle");
            string videoBundle = Path.Combine(aaDir, "defaultlocalgroup_assets__videos_ghi.bundle");

            File.WriteAllBytes(storeBundle, new byte[4096]);
            File.WriteAllBytes(trackBundle, new byte[512]);
            File.WriteAllBytes(videoBundle, new byte[128]);

            Assert.Equal(trackBundle, DeflateBundleService.FindMainBundle(root));
            var ordered = DeflateBundleService.FindCandidateBundles(root);
            Assert.Equal(3, ordered.Count);
            Assert.Equal(trackBundle, ordered[0]);
            Assert.Equal(storeBundle, ordered[1]);
            Assert.Equal(videoBundle, ordered[2]);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void FindMainBundle_SupportsLegacyAllBundle()
    {
        string root = Path.Combine(Path.GetTempPath(), "deflate_bms_legacy_" + Guid.NewGuid().ToString("N"));
        try
        {
            string aaDir = Path.Combine(root, "DEFLATE_Data", "StreamingAssets", "aa", "StandaloneWindows64");
            Directory.CreateDirectory(aaDir);
            string allBundle = Path.Combine(aaDir, "defaultlocalgroup_assets_all_legacy.bundle");
            string otherBundle = Path.Combine(aaDir, "other_large.bundle");

            File.WriteAllBytes(allBundle, new byte[256]);
            File.WriteAllBytes(otherBundle, new byte[2048]);

            Assert.Equal(allBundle, DeflateBundleService.FindMainBundle(root));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
