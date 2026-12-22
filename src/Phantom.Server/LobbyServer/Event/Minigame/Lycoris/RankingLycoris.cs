using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

[GameRequest("/event/minigame/lycoris/getranking")]
public class RankingLycoris : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetMiniGameLycorisRanking>();
        var user = GetUser();
        ResGetMiniGameLycorisRanking response;
        lock (user)
        {
            response = LycorisGame.Ranking(user, req.EventId);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
