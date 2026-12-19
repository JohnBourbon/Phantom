using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

[GameRequest("/event/minigame/scenariochoice/tutorial/get")]
public class GetTutorial : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetScenarioChoiceTutorial>();
        var user = GetUser();
        ResGetScenarioChoiceTutorial response;
        lock (user)
        {
            var state = ScenarioChoiceMain.State(user, req.ScenarioChoiceManagerTableId);

            response = new ResGetScenarioChoiceTutorial { IsTutorialCompleted = state.TutorialCompleted };
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
