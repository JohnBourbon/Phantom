using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

[GameRequest("/event/minigame/scenariochoice/album/acquire")]
public class ClaimAlbum : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqAcquireScenarioChoiceAlbumReward>();
        var user = GetUser();
        ResAcquireScenarioChoiceAlbumReward response;
        lock (user)
        {
            var state = ScenarioChoiceMain.State(user, req.ScenarioChoiceManagerTableId);

            response = new ResAcquireScenarioChoiceAlbumReward { Reward = ScenarioChoiceMain.Claim(user, req.ScenarioChoiceManagerTableId, req.ScenarioChoiceAlbumTableIdList, true) };
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
