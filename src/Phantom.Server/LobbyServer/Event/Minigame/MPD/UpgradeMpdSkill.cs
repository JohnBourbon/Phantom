namespace Phantom.Server.LobbyServer.Event.Minigame.MPD;

[GameRequest("/event/minigame/mpd/skill/upgrade")]
public class UpgradeMpdSkill : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqUpgradeMpdSkill>();
        var response = MpdService.Upgrade(GetUser(), req.SkillType);
        await WriteDataAsync(response);
    }
}
