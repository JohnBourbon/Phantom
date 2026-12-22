using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

[GameRequest("/event/minigame/scenariochoice/reddot")]
public class GetRedDot : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqExistScenarioChoiceRedDotData>();
        var user = GetUser();
        ResExistScenarioChoiceRedDotData response;
        lock (user)
        {
            var state = ScenarioChoiceMain.State(user, req.ScenarioChoiceManagerTableId);

            response = new ResExistScenarioChoiceRedDotData { HasScenarioChoiceEntered = state.HasEntered,
                HasRedDot = !state.HasEntered || state.Items.Values.Any(x => x) || state.Albums.Values.Any(x => x) ||
                    Phantom.Server.Data.GameData.Instance.ScenarioChoiceProgressRewardTable.Keys.Any(id => ScenarioChoiceMain.HasProgressReward(user, req.ScenarioChoiceManagerTableId, id)) };
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
