namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/log/buildbuilding")]
public sealed class BuildBuilding : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqLogBuildRebuildEdenBuilding>();
        EdenActions.Record(GetUser(), state => EdenActions.Build(state, req.Building));
        await WriteDataAsync(new ResLogBuildRebuildEdenBuilding());
    }
}
