using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event;

internal static class LoginStamps
{
    internal static IGrouping<int, LoginEventRecord>[] GetDays(int eventId) =>
        GameData.Instance.LoginEventTable.Values
            .Where(entry => entry.EventId == eventId && entry.Day > 0)
            .GroupBy(entry => entry.Day)
            .OrderBy(day => day.Key)
            .ToArray();

    // Call while holding the user lock. Days stores claims separately from attendance.
    internal static (LoginEventData State, bool Changed) UpdateAttendance(
        User user, int eventId, IGrouping<int, LoginEventRecord>[] stamps, DateTime now)
    {
        if (!user.LoginEventInfo.TryGetValue(eventId, out var state))
        {
            state = new LoginEventData();
            user.LoginEventInfo.Add(eventId, state);
        }

        bool hasAttendance = state.LastDate > 0;
        int previousDay = state.AttendanceDay ?? GetLegacyAttendanceDay(state, stamps);

        int nextDay = previousDay;
        bool newResetDay = !hasAttendance ||
            User.GetDailyMissionDay(new DateTime(state.LastDate, DateTimeKind.Utc)) < User.GetDailyMissionDay(now);

        if (previousDay == 0 || (newResetDay && hasAttendance))
            nextDay = stamps.FirstOrDefault(day => day.Key > previousDay)?.Key ?? previousDay;

        if (!newResetDay && nextDay == state.AttendanceDay)
            return (state, false);

        state.AttendanceDay = nextDay;
        if (newResetDay)
            state.LastDate = now.Ticks;
        return (state, true);
    }

    private static int GetLegacyAttendanceDay(LoginEventData state, IGrouping<int, LoginEventRecord>[] stamps)
    {
        int lastClaimed = stamps.LastOrDefault(day => state.Days.Contains(day.Key))?.Key ?? 0;
        // Previous builds wrote either the number of table rows or the final stamp day
        // into LastDay. Even a saved LastDate does not make those values trustworthy.
        bool hasPartialAttendance = state.LastDate > 0 &&
            state.LastDay < stamps[^1].Key &&
            state.LastDay != stamps.Sum(day => day.Count()) &&
            stamps.Any(day => day.Key == state.LastDay);

        return hasPartialAttendance ? Math.Max(lastClaimed, state.LastDay) : lastClaimed;
    }

    internal static int GetAvailableDay(User user, LoginEventData state, IGrouping<int, LoginEventRecord>[] stamps) =>
        user.CompleteLoginStampAttendance ? stamps[^1].Key : state.AttendanceDay.GetValueOrDefault();

    internal static NetRewardData Claim(User user, int eventId, int? requestedDay = null)
        => Claim(user, eventId, requestedDay, out _);

    internal static NetRewardData Claim(User user, int eventId, int? requestedDay, out int lastClaimedDay)
    {
        lastClaimedDay = 0;
        var stamps = GetDays(eventId);
        if (stamps.Length == 0)
            return new NetRewardData();

        lock (user)
        {
            var now = DateTime.UtcNow;
            if (eventId == RaidRushNavigation.LoginEventId && !RaidRushNavigation.LoginIsOpen(now))
                return new NetRewardData();

            var (state, changed) = UpdateAttendance(user, eventId, stamps, now);
            int availableDay = GetAvailableDay(user, state, stamps);
            var claimable = stamps
                .Where(day => day.Key <= availableDay && !state.Days.Contains(day.Key))
                .Where(day => requestedDay == null || day.Key == requestedDay)
                .ToArray();

            var reward = new NetRewardData();
            if (claimable.Length > 0)
            {
                // Resolve every reward before applying any inventory changes.
                var records = claimable.SelectMany(day => day)
                    .Select(entry => GameData.Instance.GetRewardTableEntry(entry.RewardId)
                        ?? throw new InvalidOperationException($"Unknown login reward {entry.RewardId}"))
                    .ToArray();

                reward = RewardUtils.RegisterRewardsForUser(user, new RewardRecord
                {
                    UserExp = records.Sum(record => record.UserExp),
                    Rewards = records.SelectMany(record => record.Rewards ?? []).ToArray()
                });

                state.Days.AddRange(claimable.Select(day => day.Key));
                lastClaimedDay = claimable[^1].Key;
                // AttendanceDay stays as it is: days claimed early with CompleteLoginStampAttendance
                // must not count as attended once the option is turned off.
                changed = true;
            }

            if (changed)
                JsonDb.Save();

            return reward;
        }
    }
}
