namespace Phantom.Server.LobbyServer.Tower;

[GameRequest("/tower/cleartower")]
public class ClearTower : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqClearTower req = await ReadData<ReqClearTower>();

        User user = GetUser();
        var reward = TowerHelper.Finish(user, req.TowerId, req.TeamNumber, req.BattleResult == 1);
        ResClearTower response = new();
        if (reward != null)
            response.Reward = reward;
        await WriteDataAsync(response);
    }
}
