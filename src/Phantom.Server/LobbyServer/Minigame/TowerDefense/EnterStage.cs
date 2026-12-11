using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Minigame.TowerDefense;

[GameRequest("/arcade/towerdefense/enterstage")]
public class EnterStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterArcadeTowerDefenseStage req = await ReadData<ReqEnterArcadeTowerDefenseStage>();
        User user = GetUser();
        ResEnterArcadeTowerDefenseStage response = new();


        if (user.TowerDefenseDatas.TryGetValue(req.ArcadeManagerId, out TowerDefenseData? data))
        {
            data.LastEnteredStageId = req.StageId;
        }

        user.AddTrigger(Trigger.EventTowerDefensePlayCheck, 1, req.StageId);

        JsonDb.Save();
        // TODO
        await WriteDataAsync(response);
    }
}