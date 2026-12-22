namespace Phantom.Server.LobbyServer.Event.Minigame.MPD;

[GameRequest("/event/minigame/mpd/mission/reward")]
public class ObtainMpdMissionReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqObtainMpdMissionReward>();
        var response = MpdService.Claim(GetUser(), req);
        await WriteDataAsync(response);
    }
}
