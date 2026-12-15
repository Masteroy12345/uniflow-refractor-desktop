using UniFlow.Desktop.Config;
using UniFlow.Desktop.Services;
using Xunit;

namespace UniFlow.Desktop.Tests;

public sealed class VisioHubServiceTests
{
    [Fact]
    public void AppConfigExposesVisioCloudDefaults()
    {
        Assert.Equal("https://visio.plastitrace.site", AppConfig.DefaultVisioCloudHttpUrl);
        Assert.Equal("wss://visio.plastitrace.site/ws", AppConfig.DefaultVisioCloudWsUrl);
        Assert.StartsWith("https://", AppConfig.VisioCloudHttpUrl);
        Assert.StartsWith("wss://", AppConfig.VisioCloudWsUrl);
    }

    [Theory]
    [InlineData("INF204-AMPHI", "INF204-AMPHI")]
    [InlineData("  MAT 102 TD! ", "MAT-102-TD")]
    [InlineData("", "UNIFLOW-AMPHI")]
    [InlineData(null, "UNIFLOW-AMPHI")]
    public void NormalizeRoomIdCleansAndFallsBack(string? raw, string expected)
    {
        Assert.Equal(expected, VisioHubService.NormalizeRoomId(raw));
    }

    [Fact]
    public void UrlBuildersProduceExpectedCloudAndPortalUrls()
    {
        Assert.Equal(
            "https://visio.plastitrace.site/visio?room=INF301-IA",
            VisioHubService.BuildDirectVideoUrl("INF301-IA", "https://visio.plastitrace.site/"));
        Assert.Equal(
            "wss://visio.plastitrace.site/ws?room=INF301-IA",
            VisioHubService.BuildWebSocketUrl("INF301-IA", "wss://visio.plastitrace.site/ws"));
        Assert.Equal(
            "https://uniflow-web-test.vercel.app/#/visio?room=INF301-IA",
            VisioHubService.BuildWebPortalUrl("INF301-IA"));
    }

    [Fact]
    public void ParseRoomsJsonParsesRoomsAndDefaultsCleanly()
    {
        const string json = """
        {
          "ok": true,
          "rooms": [
            {
              "id": "INF204-AMPHI",
              "title": "INF 204 · Architecture",
              "courseCode": "INF 204",
              "hostName": "Pr. Mvondo",
              "filiere": "Informatique",
              "niveau": "L2",
              "participantCount": 3,
              "isLive": true,
              "joinUrl": "https://visio.plastitrace.site/visio?room=INF204-AMPHI",
              "webUrl": "https://uniflow-web-test.vercel.app/#/visio?room=INF204-AMPHI",
              "wsUrl": "wss://visio.plastitrace.site/ws?room=INF204-AMPHI"
            }
          ]
        }
        """;

        var rooms = VisioHubService.ParseRoomsJson(json);

        var room = Assert.Single(rooms);
        Assert.Equal("INF204-AMPHI", room.Id);
        Assert.Equal("INF 204 · Architecture", room.Title);
        Assert.Equal(3, room.ParticipantCount);
        Assert.True(room.IsLive);
        Assert.Equal("En direct", room.StatusLabel);
    }

    [Fact]
    public void ParseCreatedRoomJsonReturnsCreatedRoom()
    {
        const string json = """
        {
          "ok": true,
          "room": {
            "id": "PHY201-LAB",
            "title": "TP Electronique",
            "courseCode": "PHY 201",
            "hostName": "Dr. Bassong",
            "participantCount": 0,
            "isLive": false
          }
        }
        """;

        var room = VisioHubService.ParseCreatedRoomJson(json);

        Assert.NotNull(room);
        Assert.Equal("PHY201-LAB", room!.Id);
        Assert.Equal("Prête", room.StatusLabel);
        Assert.Equal("https://visio.plastitrace.site/visio?room=PHY201-LAB", room.JoinUrl);
    }
}
