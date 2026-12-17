using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

[GameRequest("/event/minigame/lycoris/clearmission")]
public class ClearLycoris : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqClearMiniGameLycorisMission>();
        var user = GetUser();
        ResClearMiniGameLycorisMission response;
        lock (user)
        {
            response = LycorisGame.Clear(user, req);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
