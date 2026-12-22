using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/getbadge")]
public class GetBadgeData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetRebuildEdenBadge>();
        var user = GetUser();
        ResGetRebuildEdenBadge response;
        lock (user)
        {
            response = new ResGetRebuildEdenBadge { Exists = EdenGame.Badge(user) };
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
