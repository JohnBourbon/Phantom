using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.FavoriteItem;

[GameRequest("/favoriteitem/quest/stage/enter")]
public class EnterFavoriteItemQuestStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterFavoriteItemQuestStage req = await ReadData<ReqEnterFavoriteItemQuestStage>();
        User user = GetUser();

        user.AddTrigger(Trigger.CampaignStart, 1, req.StageId);

        JsonDb.Save();

        ResEnterFavoriteItemQuestStage response = new();
        await WriteDataAsync(response);
    }
}
