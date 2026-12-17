using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

[GameRequest("/event/minigame/lycoris/getdata")]
public class GetLycorisData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqMiniGameLycorisDataInfo>();
        var user = GetUser();
        ResMiniGameLycorisDataInfo response;
        lock (user)
        {
            response = LycorisGame.Get(user, req.EventId);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
