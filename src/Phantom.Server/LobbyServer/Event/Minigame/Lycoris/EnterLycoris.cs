using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

[GameRequest("/event/minigame/lycoris/entermission")]
public class EnterLycoris : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqEnterMiniGameLycorisMission>();
        var user = GetUser();
        ResEnterMiniGameLycorisMission response;
        lock (user)
        {
            response = LycorisGame.Enter(user, req.MissionId);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
