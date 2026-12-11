using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using Org.BouncyCastle.Ocsp;

namespace Phantom.Server.LobbyServer.Tower;

[GameRequest("/tower/cleartower")]
public class ClearTower : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqClearTower req = await ReadData<ReqClearTower>();

        ResClearTower response = new();
        User user = GetUser();

        if (req.BattleResult == 1) response.Reward = TowerHelper.CompleteTower(user, req.TowerId);

        JsonDb.Save();
        await WriteDataAsync(response);
    }
}