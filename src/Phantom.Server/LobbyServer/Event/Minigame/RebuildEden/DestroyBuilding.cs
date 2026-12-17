namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/log/destroybuilding")]
public sealed class DestroyBuilding : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqLogDestroyRebuildEdenBuilding>();
        EdenActions.Record(GetUser(), state => EdenActions.Destroy(state, req.Building));
        await WriteDataAsync(new ResLogDestroyRebuildEdenBuilding());
    }
}
