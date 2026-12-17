using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

[GameRequest("/event/minigame/scenariochoice/progress/acquire")]
public class ClaimProgress : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqAcquireScenarioChoiceProgressReward>();
        var user = GetUser();
        ResAcquireScenarioChoiceProgressReward response;
        lock (user)
        {
            var state = ScenarioChoiceMain.State(user, req.ScenarioChoiceManagerTableId);

            response = new ResAcquireScenarioChoiceProgressReward { Reward = ScenarioChoiceMain.Claim(user, req.ScenarioChoiceManagerTableId, req.ScenarioChoiceProgressRewardTableIdList, false) };
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
