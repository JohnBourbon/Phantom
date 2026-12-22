using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

[GameRequest("/event/minigame/scenariochoice/items/check")]
public class CheckItems : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqCheckScenarioChoiceItems>();
        var user = GetUser();
        ResCheckScenarioChoiceItems response;
        lock (user)
        {
            var state = ScenarioChoiceMain.State(user, req.ScenarioChoiceManagerTableId);
            foreach (int id in state.Items.Keys.ToList()) state.Items[id] = false;
            response = new ResCheckScenarioChoiceItems();
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
