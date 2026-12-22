namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/log/upgradebuilding")]
public sealed class UpgradeBuilding : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqLogUpgradeRebuildEdenBuilding>();
        EdenActions.Record(GetUser(), state => EdenActions.Upgrade(state, req.Building, req.AfterLevel));
        await WriteDataAsync(new ResLogUpgradeRebuildEdenBuilding());
    }
}
