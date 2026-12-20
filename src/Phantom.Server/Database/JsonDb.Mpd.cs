using Phantom.Server.Data;
using Phantom.Server.Models;

namespace Phantom.Server.Database;

internal partial class JsonDb
{
    internal static void SaveMpd(User user, int eventId, MpdEventState state, User? rewards = null)
    {
        lock (SaveLock)
        {
            using var context = GameContext.CreateNew();
            var previousEvents = user.MpdEvents;
            var previousItems = user.Items;
            var previousCurrency = user.Currency;
            var previousBackgrounds = user.BackgroundList;
            var previousStickers = user.StickerList;
            user.MpdEvents = new(previousEvents) { [eventId] = state };
            if (rewards != null)
            {
                user.Items = rewards.Items;
                user.Currency = rewards.Currency;
                user.BackgroundList = rewards.BackgroundList;
                user.StickerList = rewards.StickerList;
            }
            try
            {
                // Save rewards and their claim/finish receipts in the same SQLite transaction.
                RecordMpdDailyRewardTrigger(context, user, state);
                WriteChanges(context, Instance);
            }
            catch
            {
                user.MpdEvents = previousEvents;
                user.Items = previousItems;
                user.Currency = previousCurrency;
                user.BackgroundList = previousBackgrounds;
                user.StickerList = previousStickers;
                throw;
            }
        }
    }

    internal static bool HasMpdDailyReward(User user, DateTime now)
    {
        var day = User.GetDailyMissionDay(now).DayNumber;
        return user.MpdEvents.Values.Any(state => state.IsDailyRewarded && state.DailyDay == day);
    }

    private static void RecordMpdDailyRewardTrigger(GameContext context, User user, MpdEventState state)
    {
        var now = DateTime.UtcNow;
        var day = User.GetDailyMissionDay(now);
        if (!state.IsDailyRewarded || state.DailyDay != day.DayNumber)
            return;

        var reset = GetDailyMissionStart(now);
        long start = TriggerModelNew.GetStoredTimestamp(reset);
        if (context.Triggers.Any(trigger => trigger.UserId == user.ID &&
            trigger.Type == Trigger.EventMPDRewardCheck && trigger.ConditionId == 0 && trigger.CreatedAt >= start))
            return;

        context.Triggers.Add(new TriggerModelNew
        {
            UserId = user.ID,
            Type = Trigger.EventMPDRewardCheck,
            Value = 1,
            CreatedAt = TriggerModelNew.GetStoredTimestamp(now)
        });
    }
}
