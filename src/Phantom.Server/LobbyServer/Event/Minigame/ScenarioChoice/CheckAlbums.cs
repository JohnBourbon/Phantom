using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

[GameRequest("/event/minigame/scenariochoice/albums/check")]
public class CheckAlbums : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqCheckScenarioChoiceAlbums>();
        var user = GetUser();
        ResCheckScenarioChoiceAlbums response;
        lock (user)
        {
            var state = ScenarioChoiceMain.State(user, req.ScenarioChoiceManagerTableId);
            foreach (int id in state.Albums.Keys.ToList()) state.Albums[id] = false;
            response = new ResCheckScenarioChoiceAlbums();
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
