namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/log/setunittobuilding")]
public sealed class SetUnitToBuilding : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqLogSetRebuildEdenUnitToBuilding>();
        EdenActions.Record(GetUser(), state => EdenActions.Assign(state, req.SetBuilding, req.SetUnitId, req.RemovedBuilding));
        await WriteDataAsync(new ResLogSetRebuildEdenUnitToBuilding());
    }
}
