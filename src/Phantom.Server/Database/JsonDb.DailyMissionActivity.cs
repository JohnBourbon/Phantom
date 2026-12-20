using Phantom.Server.Data;
using Phantom.Server.Models;

namespace Phantom.Server.Database;

internal partial class JsonDb
{
    internal static void SyncDailyMissionActivity(User user)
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
            if (context.ChangeTracker.HasChanges())
                context.SaveChanges();
        }
    }

    internal static DateTime GetDailyMissionStart(DateTime now) =>
        now.AddHours(-Instance.ResetHourUtcTime).Date.AddHours(Instance.ResetHourUtcTime);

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
