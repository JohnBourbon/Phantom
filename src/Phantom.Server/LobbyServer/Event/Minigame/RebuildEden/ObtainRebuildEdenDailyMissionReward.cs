using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/obtaindailymissionreward")]
public class ObtainRebuildEdenDailyMissionReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqObtainRebuildEdenDailyMissionReward>();
        var user = GetUser();
        ResObtainRebuildEdenDailyMissionReward response;
        lock (user)
        {
            response = new ResObtainRebuildEdenDailyMissionReward { Reward = EdenGame.Claim(user, req.MissionIds, true) };
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
