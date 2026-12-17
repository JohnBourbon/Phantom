using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

[GameRequest("/event/minigame/lycoris/receivetaskreward")]
public class TasksLycoris : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqMiniGameLycorisReceiveTaskReward>();
        var user = GetUser();
        ResMiniGameLycorisReceiveTaskReward response;
        lock (user)
        {
            response = LycorisGame.Tasks(user, req);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
