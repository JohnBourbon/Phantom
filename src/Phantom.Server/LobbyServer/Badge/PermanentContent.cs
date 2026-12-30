using Google.Protobuf.WellKnownTypes;
using Phantom.Server.LobbyServer.Arena;

namespace Phantom.Server.LobbyServer.Badge;

[GameRequest("/badge/permanentcontent")]
public class PermanentContent : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqPermanentContentBadgeData>();
        _ = GetUser();

        ResPermanentContentBadgeData response = new();
        response.ChampionArenaBadgeData = UnavailableArena.ChampionBadge();
        response.SoloRaidMuseumBadgeData = new();
        // The Arena entrance and its parent Ark badge use the content entry time
        // separately from the unlock notices for the individual Arena modes.
        response.ContentEnterTimes.Add(new NetContentEnterTimeData
        {
            ContentType = NetEnteredContentType.Arena,
            EnteredAt = Timestamp.FromDateTime(DateTime.UtcNow)
        });

        await WriteDataAsync(response);
    }
}
