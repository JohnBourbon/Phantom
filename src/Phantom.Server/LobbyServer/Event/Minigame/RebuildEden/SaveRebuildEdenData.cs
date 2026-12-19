using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/save")]
public class SaveRebuildEdenData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSaveRebuildEdenData>();
        var user = GetUser();
        ResSaveRebuildEdenData response;
        lock (user)
        {
            response = EdenGame.Save(user, req);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
