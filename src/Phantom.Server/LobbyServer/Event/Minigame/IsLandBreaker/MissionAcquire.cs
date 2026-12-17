using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Minigame;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Minigame.IsLandBreaker;

[GameRequest("/event/minigame/islandbreaker/mission/acquire")]
public class MissionAcquire : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqAcquireMiniGameIslandBreakerMissionReward>();
        var user = GetUser();
        var response = new ResAcquireMiniGameIslandBreakerMissionReward { Reward = new NetRewardData() };
        lock (user)
        {
            if (user.IsLandBreakerDatas.TryGetValue(req.IslandBreakerId, out var state))
            {
                foreach (int id in req.MissionIds.Distinct())
                {
                    var configured = GameData.Instance.EventIslandBreakerMissionTable.GetValueOrDefault(id);
                    if (configured == null || !state.Missions.TryGetValue(id, out var progress) ||
                        progress.Rewarded || progress.Progress < configured.ConditionValue ||
                        GameData.Instance.GetRewardTableEntry(configured.RewardId) == null)
                        continue;
                    response.Reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, configured.RewardId));
                    progress.Rewarded = true;
                }
                response.UpdatedMissions.AddRange(MiniGameHelper
                    .ToProtoDict<int, NetMiniGameIslandBreakerMission, MiniGameIslandBreakerMission>(state.Missions).Values);
                JsonDb.Save();
            }
        }
        await WriteDataAsync(response);
    }
}
