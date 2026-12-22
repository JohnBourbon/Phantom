using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.AZX;

[GameRequest("/event/minigame/azx/enter")]
public class EnterAzx : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // ReqEnterMiniGameAzx Fields
        //  int AzxId
        //  int PlayBoardId
        //  int PlayCharacterId
        ReqEnterMiniGameAzx req = await ReadData<ReqEnterMiniGameAzx>();
        User user = GetUser();

        // ResEnterMiniGameAzx Fields
        //  int PreviousSRankCount
        ResEnterMiniGameAzx response = new()
        {
            PreviousSRankCount = 0
        };

        if (req.AzxId > 0 && req.PlayBoardId > 0 && req.PlayCharacterId > 0)
            lock (user) { AzxHelper.EnterAzx(user, ref response, req.AzxId, req.PlayBoardId, req.PlayCharacterId); }

        JsonDb.Save();
        await WriteDataAsync(response);
    }
}
