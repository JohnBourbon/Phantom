using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

[GameRequest("/event/minigame/scenariochoice/entered/set")]
public class SetEntered : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetScenarioChoiceEntered>();
        var user = GetUser();
        ResSetScenarioChoiceEntered response;
        lock (user)
        {
            var state = ScenarioChoiceMain.State(user, req.ScenarioChoiceManagerTableId);
            state.HasEntered = true;
            response = new ResSetScenarioChoiceEntered();
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
