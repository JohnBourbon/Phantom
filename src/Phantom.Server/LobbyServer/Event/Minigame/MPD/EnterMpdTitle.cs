namespace Phantom.Server.LobbyServer.Event.Minigame.MPD;

[GameRequest("/event/minigame/mpd/enter")]
public class EnterMpdTitle : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqEnterMpdTitle>();
        var response = MpdService.Enter(GetUser());
        await WriteDataAsync(response);
    }
}
