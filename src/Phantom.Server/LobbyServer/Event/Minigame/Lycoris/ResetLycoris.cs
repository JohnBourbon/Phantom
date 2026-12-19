using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

[GameRequest("/event/minigame/lycoris/resetskill")]
public class ResetLycoris : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqMiniGameLycorisResetSkill>();
        var user = GetUser();
        ResMiniGameLycorisResetSkill response;
        lock (user)
        {
            response = LycorisGame.Reset(user, req.EventId);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
