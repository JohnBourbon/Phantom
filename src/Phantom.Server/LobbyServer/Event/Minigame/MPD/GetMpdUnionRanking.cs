namespace Phantom.Server.LobbyServer.Event.Minigame.MPD;

[GameRequest("/event/minigame/mpd/union-ranking")]
public class GetMpdUnionRanking : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetMpdUnionRanking>();
        var response = MpdService.UnionRanking(GetUser());
        await WriteDataAsync(response);
    }
}
