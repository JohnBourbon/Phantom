using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Mission;

[GameRequest("/mission/obtain/weekly")]
public class ObtainWeekly : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainWeeklyMissionReward req = await ReadData<ReqObtainWeeklyMissionReward>();
        User user = GetUser();
        ResObtainWeeklyMissionReward response;
        lock (user)
            response = ClaimWeeklyMissions(user, req);

        await WriteDataAsync(response);
    }

    private ResObtainWeeklyMissionReward ClaimWeeklyMissions(User user, ReqObtainWeeklyMissionReward req)
    {
        user.ResetDataIfNeeded();
        ResObtainWeeklyMissionReward response = new();

        List<NetRewardData> rewards = [];

        int total_points = 0;

        foreach (int item in req.TidList)
        {
            if (user.WeeklyResetableData.CompletedWeeklyMissions.Contains(item)) continue;

            if (!GameData.Instance.TriggerTable.TryGetValue(item, out TriggerRecord? key)) throw new Exception("unknown TID");
            if (key.HandlerType != HandlerType.MissionWeekly)
                continue;
            if (key.Trigger == Trigger.GachaCharacter && !HasWeeklyRecruitmentProgress(user, key.ConditionValue))
                continue;

            user.WeeklyResetableData.CompletedWeeklyMissions.Add(item);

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
            user.AddTrigger(Trigger.PointRewardWeekly, total_points);
        user.WeeklyResetableData.WeeklyMissionPoints += total_points;

        response.Reward = NetUtils.MergeRewards(rewards, user);
        response.EventBonusReward = new() { PassPoint = new() };
        response.Reward.PassPoint = new();

        JsonDb.Save();

        return response;
    }

    private bool HasWeeklyRecruitmentProgress(User user, int required)
    {
        long startTicks = TriggerModelNew.GetStoredTimestamp(user.WeeklyResetableData.WeekStartedAt);
        long pulls = GameContext.Triggers.Where(trigger => trigger.UserId == user.ID &&
            trigger.Type == TriggerModelNew.RecordedRecruitment && trigger.CreatedAt >= startTicks)
            .Sum(trigger => (long)trigger.Value);
        return pulls >= required;
    }
}
