using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

[GameRequest("/event/minigame/scenariochoice/tutorial/set")]
public class SetTutorial : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetScenarioChoiceTutorial>();
        var user = GetUser();
        ResSetScenarioChoiceTutorial response;
        lock (user)
        {
            var state = ScenarioChoiceMain.State(user, req.ScenarioChoiceManagerTableId);
            state.TutorialCompleted = true;
            response = new ResSetScenarioChoiceTutorial();
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
