namespace Phantom.Server.LobbyServer.Event.Minigame.MPD;

[GameRequest("/event/minigame/mpd/skill/reset")]
public class ResetMpdSkill : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqResetMpdSkill>();
        var response = MpdService.ResetSkills(GetUser());
        await WriteDataAsync(response);
    }
}
