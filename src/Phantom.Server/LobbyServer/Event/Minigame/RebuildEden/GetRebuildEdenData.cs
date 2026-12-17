using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/get")]
public class GetRebuildEdenData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetRebuildEdenData>();
        var user = GetUser();
        ResGetRebuildEdenData response;
        lock (user)
        {
            response = EdenGame.Get(user);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
