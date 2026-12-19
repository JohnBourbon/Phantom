namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/log/fireunit")]
public sealed class FireUnit : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqLogFireRebuildEdenUnit>();
        EdenActions.Record(GetUser(), state => EdenActions.Fire(state, req.UnitId));
        await WriteDataAsync(new ResLogFireRebuildEdenUnit());
    }
}
