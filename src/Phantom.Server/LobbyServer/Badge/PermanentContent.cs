using Phantom.Server.LobbyServer.Arena;

namespace Phantom.Server.LobbyServer.Badge;

[GameRequest("/badge/permanentcontent")]
public class PermanentContent : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqPermanentContentBadgeData req = await ReadData<ReqPermanentContentBadgeData>();
        User user = GetUser();

        ResPermanentContentBadgeData response = new();
        response.ChampionArenaBadgeData = UnavailableArena.ChampionBadge();
        response.SoloRaidMuseumBadgeData = new();
        // TODO

        await WriteDataAsync(response);
    }
}
