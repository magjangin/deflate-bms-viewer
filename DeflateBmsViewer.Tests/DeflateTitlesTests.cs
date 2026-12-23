using DeflateBmsViewer.Services;
using Xunit;

namespace DeflateBmsViewer.Tests;

public sealed class DeflateTitlesTests
{
    private const string Guid = "58b4c972-83fc-47de-97b5-061cbb004311";

    private static BehaviourBytes Track(string guid, int flag = 0, string mark = "") => new BehaviourBytes()
        .Text("").Text(guid).Int(flag).Text("dlep01").Text("Night Wander ").Text("n").Text("小野道ono")
        .Text("앨범").Text("음반사").Text("채보").Text("그림").Pointer(3, 174).Text(mark).Text("https://example.com/");

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "FUN")]
    public void TryParse_ReadsTitleArtistLevelsAndJacket(int flag, string mark)
    {
        byte[] data = Track(Guid, flag, mark).Text("_track/005/ez/005_ez.asset").Int(3).Text("").Int(0).Text("_track/005/hd/005_hd.asset").Int(6).ToArray();

        Assert.Equal(new TrackInfo("005", "Night Wander", "小野道ono", "3 / 6", 3, 174), DeflateTitles.TryParse(data));
    }

    [Fact]
    public void TryParse_IgnoresOtherData()
    {
        Assert.Null(DeflateTitles.TryParse(new byte[200]));
        Assert.Null(DeflateTitles.TryParse(Track(Guid).ToArray())); // 채보 경로가 없이 끝난다.
        Assert.Null(DeflateTitles.TryParse(Track(Guid).Text("").Int(0).Text("").Int(0).Text("").Int(0).ToArray()));
        Assert.Null(DeflateTitles.TryParse([]));
    }
}
