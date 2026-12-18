using DeflateBmsViewer.Services;
using Xunit;

namespace DeflateBmsViewer.Tests;

public sealed class BundleGuardTests
{
    [Fact]
    public void IsValidResourceSlice_AcceptsInBoundsSlice()
    {
        Assert.True(DeflateBundleService.IsValidResourceSlice(
            dirOffset: 100,
            dirSize: 1000,
            offset: 200,
            size: 300,
            streamLength: 2000));
    }

    [Theory]
    [InlineData(-1, 1000, 0, 100, 2000)]           // negative dirOffset
    [InlineData(100, -1, 0, 100, 2000)]            // negative dirSize
    [InlineData(100, 1000, -1, 100, 2000)]         // negative offset
    [InlineData(100, 1000, 0, 0, 2000)]            // zero size
    [InlineData(100, 1000, 0, -50, 2000)]          // negative size
    [InlineData(100, 1000, 0, 300L * 1024 * 1024, 1_000_000_000)] // exceeds 256 MiB OOM cap
    [InlineData(100, 1000, 0, (long)int.MaxValue + 1, 5_000_000_000)] // int overflow
    [InlineData(100, 1000, 900, 200, 2000)]        // exceeds dirSize
    [InlineData(100, 1000, 0, 1000, 500)]          // exceeds streamLength
    public void IsValidResourceSlice_RejectsInvalidOrOversizedSlices(
        long dirOffset, long dirSize, long offset, long size, long streamLength)
    {
        Assert.False(DeflateBundleService.IsValidResourceSlice(dirOffset, dirSize, offset, size, streamLength));
    }
}
