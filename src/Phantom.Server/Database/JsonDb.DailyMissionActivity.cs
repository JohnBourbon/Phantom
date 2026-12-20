using Phantom.Server.Data;
using Phantom.Server.LobbyServer.Pass;
using Phantom.Server.Models;

namespace Phantom.Server.Database;

internal partial class JsonDb
{
    internal static void SyncDailyMissionActivity(User user, bool includePassProgress = false)
    {
        lock (user)
        lock (SaveLock)
        {
            var now = DateTime.UtcNow;
            var start = GetDailyMissionStart(now);
            using var context = GameContext.CreateNew();
            int sent = Instance.Friends.Gifts.Count(gift => gift.Sender == user.ID && gift.SentDay == start);
            SyncDailyActivityTrigger(context, user.ID, Trigger.SendFriendShipPoint, sent, start, now);
            SyncDailyActivityTrigger(context, user.ID, Trigger.EventMPDRewardCheck,
                HasMpdDailyReward(user, now) ? 1 : 0, start, now);
            if (includePassProgress)
                RecordMissionPassSocialPointCredit(context, user.ID, sent, start, now);
            if (context.ChangeTracker.HasChanges())
                context.SaveChanges();
        }
    }

    internal static DateTime GetDailyMissionStart(DateTime now) =>
        now.AddHours(-Instance.ResetHourUtcTime).Date.AddHours(Instance.ResetHourUtcTime);

    private static void RecordMissionPassSocialPointCredit(GameContext context, ulong userId,
        int sent, DateTime start, DateTime now)
    {
        var pass = PassHelper.FindActiveMissionPass(now);
        if (pass == null)
            return;

        long startTicks = TriggerModelNew.GetStoredTimestamp(start);
        var progress = context.Triggers.Where(x => x.UserId == userId && x.CreatedAt >= startTicks);
        var sentByCondition = progress.Where(x => x.Type == Trigger.SendFriendShipPoint)
            .GroupBy(x => x.ConditionId)
            .Select(group => new { ConditionId = group.Key, Count = group.Sum(x => x.Value) })
            .ToDictionary(x => x.ConditionId, x => x.Count);
        int actualSent = Math.Max(sent, sentByCondition.GetValueOrDefault(0));
        var credited = progress.Where(x => x.Type == TriggerModelNew.MissionPassSocialPointCredit)
            .Select(x => x.ConditionId).ToHashSet();

        var missions = GameData.Instance.PassMissionTable.Values
            .Where(x => x.PassPointId == pass.PassPointId && PassHelper.IsSocialPointMission(x))
            .GroupBy(x => x.ConditionId);
        foreach (var group in missions)
        {
            int target = group.Max(x => x.ConditionValue);
            int missing = target - Math.Max(actualSent, sentByCondition.GetValueOrDefault(group.Key));
            if (missing <= 0 || credited.Contains(group.Key))
                continue;

            // The client reads progress separately from the claimed flag.
            // Keep this credit out of the queries that verify actual gifts sent.
            context.Triggers.Add(new TriggerModelNew
            {
                UserId = userId,
                Type = TriggerModelNew.MissionPassSocialPointCredit,
                ConditionId = group.Key,
                Value = missing,
                CreatedAt = TriggerModelNew.GetStoredTimestamp(now)
            });
        }
    }

    private static void SyncDailyActivityTrigger(GameContext context, ulong userId, Trigger type,
        int savedProgress, DateTime start, DateTime now)
    {
        long startTicks = TriggerModelNew.GetStoredTimestamp(start);
        var recorded = context.Triggers
            .Where(x => x.UserId == userId && x.Type == type && x.CreatedAt >= startTicks)
            .GroupBy(x => x.ConditionId)
            .Select(group => new { ConditionId = group.Key, Value = group.Sum(x => x.Value) })
            .ToDictionary(x => x.ConditionId, x => x.Value);
        int progress = Math.Max(savedProgress, recorded.GetValueOrDefault(0));
        if (progress <= 0)
            return;

        var data = GameData.Instance;
        var conditions = data.EventMissionListTable.Values.Where(x => x.Trigger == type)
            .Select(x => x.ConditionId)
            .Concat(data.PassMissionTable.Values.Where(x => x.ConditionType == type).Select(x => x.ConditionId))
            .Append(0).Distinct();
        foreach (int conditionId in conditions)
        {
            int missingProgress = progress - recorded.GetValueOrDefault(conditionId);
            if (missingProgress <= 0)
                continue;

            context.Triggers.Add(new TriggerModelNew
            {
                UserId = userId,
                Type = type,
                ConditionId = conditionId,
                Value = missingProgress,
                CreatedAt = TriggerModelNew.GetStoredTimestamp(now)
            });
        }
    }
}
