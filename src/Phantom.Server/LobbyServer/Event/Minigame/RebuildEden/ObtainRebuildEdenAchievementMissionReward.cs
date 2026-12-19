using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/obtainachievementmissionreward")]
public class ObtainRebuildEdenAchievementMissionReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqObtainRebuildEdenAchievementMissionReward>();
        var user = GetUser();
        ResObtainRebuildEdenAchievementMissionReward response;
        lock (user)
        {
            response = new ResObtainRebuildEdenAchievementMissionReward { Reward = EdenGame.Claim(user, req.MissionIds, false) };
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
