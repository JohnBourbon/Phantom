using Google.Protobuf.WellKnownTypes;
using Phantom.Server.LobbyServer.Arena;

namespace Phantom.Server.LobbyServer.Badge;

[GameRequest("/badge/permanentcontent")]
public class PermanentContent : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqPermanentContentBadgeData>();
        var user = GetUser();
        var response = new ResPermanentContentBadgeData
        {
            ChampionArenaBadgeData = ArenaOverview.Champion(DateTime.UtcNow),
            SoloRaidMuseumBadgeData = new()
        };
        lock (user)
        {
            if (user.ArenaOverviewEnteredUtc is { } enteredAt)
                response.ContentEnterTimes.Add(new NetContentEnterTimeData
                {
                    ContentType = NetEnteredContentType.Arena,
                    EnteredAt = Timestamp.FromDateTime(DateTime.SpecifyKind(enteredAt, DateTimeKind.Utc))
                });
        }
        await WriteDataAsync(response);
    }
}
