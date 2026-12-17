namespace Phantom.Server.LobbyServer.Event.Minigame.MPD;

[GameRequest("/event/minigame/mpd/cutscene/set-as-seen")]
public class SetMpdCutsceneAsSeen : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetMpdCutsceneAsSeen>();
        var response = MpdService.Seen(GetUser(), req.CutsceneIdList);
        await WriteDataAsync(response);
    }
}
