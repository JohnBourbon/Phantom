using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

[GameRequest("/event/minigame/lycoris/receivedailytask")]
public class DailyLycoris : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqMiniGameLycorisDailyTaskReceive>();
        var user = GetUser();
        ResMiniGameLycorisDailyTaskReceive response;
        lock (user)
        {
            response = LycorisGame.Daily(user, req.EventId);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
