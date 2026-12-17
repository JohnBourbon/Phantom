namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/log/hireunit")]
public sealed class HireUnit : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqLogHireRebuildEdenUnit>();
        EdenActions.Record(GetUser(), state => EdenActions.Hire(state, req.UnitId));
        await WriteDataAsync(new ResLogHireRebuildEdenUnit());
    }
}
