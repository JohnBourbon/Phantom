namespace Phantom.Server.LobbyServer.Event.Minigame.MPD;

[GameRequest("/event/minigame/mpd/red-dot")]
public class GetMpdRedDotData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetMpdRedDotData>();
        var response = MpdService.RedDot(GetUser());
        await WriteDataAsync(response);
    }
}
