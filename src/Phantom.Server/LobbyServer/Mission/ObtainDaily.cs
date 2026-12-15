using Phantom.Server.Data;
using Phantom.Server.Services;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Mission;

[GameRequest("/mission/obtain/daily")]
public class ObtainDaily : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainDailyMissionReward req = await ReadData<ReqObtainDailyMissionReward>();
        User user = GetUser();
        ResObtainDailyMissionReward response;
        lock (user)
            response = ClaimDailyMissions(user, req);

        await WriteDataAsync(response);
    }

    private static ResObtainDailyMissionReward ClaimDailyMissions(User user, ReqObtainDailyMissionReward req)
    {
        user.ResetDataIfNeeded();
        var day = User.GetDailyMissionDay(user.LastReset);
        int previousPoints = user.ResetableData.DailyMissionPoints;
        ResObtainDailyMissionReward response = new();
        List<NetRewardData> rewards = [];

        int total_points = 0;

        foreach (int item in req.TidList)
        {
            if (user.ResetableData.CompletedDailyMissions.Contains(item))
            {
                Logging.WriteLine("already completed daily mission", LogType.Warning);
                continue;
            }

            if (!GameData.Instance.TriggerTable.TryGetValue(item, out TriggerRecord? key)) throw new Exception("unknown TID");
            if (key.HandlerType != HandlerType.MissionDaily)
                continue;

            user.ResetableData.CompletedDailyMissions.Add(item);

            if (key.RewardId != 0)
            {
                // Actual reward
                RewardRecord rewardRecord = GameData.Instance.GetRewardTableEntry(key.RewardId) ?? throw new Exception("unable to lookup reward");
                rewards.Add(RewardUtils.RegisterRewardsForUser(user, rewardRecord));
            }
            else
            {
                // Point reward
                total_points += key.PointValue;
            }
        }

        if (total_points > 0)
            user.AddTrigger(Trigger.PointRewardDaily, total_points);
        user.ResetableData.DailyMissionPoints += total_points;

        response.Reward = NetUtils.MergeRewards(rewards, user);
        response.EventBonusReward = new() { PassPoint = new() };
        response.Reward.PassPoint = new();

        GuildService.SaveDailyMissionClaim(user, day, previousPoints, total_points);
        return response;
    }
}
