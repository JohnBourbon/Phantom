using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Character;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Mission;

[GameRequest("/event/dailymission/obtainreward")]
public class ObtainDailyMissionReward : LobbyMessage
{
    private const int DayByDayEventId = 20001;

    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqObtainDailyEventReward>();
        var user = GetUser();
        var reward = Claim(user, request);
        await WriteDataAsync(new ResObtainDailyEventReward { Reward = reward });
    }

    private NetRewardData Claim(User user, ReqObtainDailyEventReward request)
    {
        var data = GameData.Instance;
        var reward = new NetRewardData();
        var setting = data.DailyMissionEventSettingTable.Values.FirstOrDefault(e => e.EventId == request.EventId);
        if (setting is null)
            return reward;

        lock (user)
        {
            if (!HasUnlockedEvent(user, setting))
                return reward;

            if (!user.EventMissionInfo.TryGetValue(request.EventId, out var state))
                state = new EventMissionData();

            if (setting.OpenConditionDailyEventId != 0 && state.DailyEventJoinedAt == 0)
                return reward;

            if (request.EventId == AliceDiaryProgress.EventId)
                AliceDiaryProgress.Sync(user, GameContext);

            var missions = data.DailyEventTable.Values
                .Where(mission => mission.EventId == request.EventId)
                .ToDictionary(mission => mission.Id);
            var claimed = state.MissionIdList.Where(missions.ContainsKey).ToHashSet();
            var requested = request.DailyEventId.Distinct()
                .Where(missions.ContainsKey)
                .Select(id => missions[id])
                // A batch may also contain daily and final milestones.
                .OrderBy(mission => mission.Trigger switch
                {
                    Trigger.DailyEventClear => 1,
                    Trigger.EventPoint => 2,
                    _ => 0
                });

            foreach (var mission in requested)
            {
                if (((setting.OpenConditionDailyEventId != 0 || IsDayByDaySocialMission(mission)) &&
                     (state.DailyEventJoinedAt == 0 || !IsDayUnlocked(state, mission))) ||
                    claimed.Contains(mission.Id) || !IsComplete(user, mission, missions, claimed))
                    continue;

                var configuredReward = data.GetRewardTableEntry(mission.RewardId);
                if (configuredReward is null)
                    continue;

                reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, configuredReward));
                claimed.Add(mission.Id);
                state.MissionIdList.Add(mission.Id);
                state.LastDate = DateTime.UtcNow.Ticks;
                user.EventMissionInfo[request.EventId] = state;
                JsonDb.Save();

                if (!mission.IsMain && mission.Trigger != Trigger.EventPoint)
                    user.AddTrigger(Trigger.DailyEventClear, 1, mission.EventPhaseGroupId);
                if (mission.PointValue > 0)
                    user.AddTrigger(Trigger.EventPoint, mission.PointValue, mission.EventId);
            }
        }

        return reward;
    }

    internal static bool HasUnlockedEvent(User user, DailyMissionEventSettingRecord_Raw setting)
    {
        return setting.OpenConditionDailyEventId == 0 ||
            (GameData.Instance.DailyEventTable.TryGetValue(setting.OpenConditionDailyEventId, out var prerequisite) &&
                user.EventMissionInfo.TryGetValue(prerequisite.EventId, out var previousEvent) &&
                previousEvent.MissionIdList.Contains(prerequisite.Id));
    }

    internal static bool IsDayUnlocked(EventMissionData state, DailyEventRecord mission)
    {
        if (mission.EventPhaseType is EventPhaseType.None or EventPhaseType.Final)
            return true;

        return DateTime.UtcNow.Ticks >= state.DailyEventJoinedAt +
            ((int)mission.EventPhaseType - 1) * TimeSpan.TicksPerDay;
    }

    private static bool IsDayByDaySocialMission(DailyEventRecord mission) =>
        mission.EventId == DayByDayEventId && mission.Trigger == Trigger.SendFriendShipPoint;

    internal static void SyncDayByDaySocialPoints(User user, GameContext context)
    {
        lock (user)
        {
            var data = GameData.Instance;
            var setting = data.DailyMissionEventSettingTable.Values.FirstOrDefault(entry => entry.EventId == DayByDayEventId);
            if (setting is null || !HasUnlockedEvent(user, setting))
                return;

            var joinedAt = EventHelper.GetDailyMissionEventStart(user, DayByDayEventId);
            var state = user.EventMissionInfo[DayByDayEventId];
            var missions = data.DailyEventTable.Values.Where(mission => IsDayByDaySocialMission(mission) &&
                IsDayUnlocked(state, mission) && !state.MissionIdList.Contains(mission.Id));

            foreach (var group in missions.GroupBy(mission => mission.ConditionId))
            {
                var progress = context.Triggers.Where(trigger => trigger.UserId == user.ID &&
                    (trigger.Type == Trigger.SendFriendShipPoint ||
                     trigger.Type == TriggerModelNew.MissionPassSocialPointCredit ||
                     trigger.Type == TriggerModelNew.DayByDaySocialPointCredit));
                if (group.Key != 0)
                    progress = progress.Where(trigger => trigger.ConditionId == group.Key);

                long total = progress.Sum(trigger => (long)trigger.Value);
                int highest = progress.Max(trigger => (int?)trigger.Value) ?? 0;
                long missing = group.Max(mission => mission.IsStack
                    ? mission.ConditionValue - total
                    : highest >= mission.ConditionValue ? 0 : mission.ConditionValue);
                if (missing <= 0)
                    continue;

                // Send lifetime progress with the event's join date so it does not count as a new gift.
                context.Triggers.Add(new TriggerModelNew
                {
                    UserId = user.ID,
                    Type = TriggerModelNew.DayByDaySocialPointCredit,
                    ConditionId = group.Key,
                    Value = (int)missing,
                    CreatedAt = TriggerModelNew.GetStoredTimestamp(joinedAt)
                });
                context.SaveChanges();
            }
        }
    }

    private bool IsComplete(User user, DailyEventRecord mission,
        Dictionary<int, DailyEventRecord> missions, HashSet<int> claimed)
    {
        if (AliceDiaryProgress.AutoCompleteRookieArenaMissions && AliceDiaryProgress.IsRookieArenaMission(mission))
            return true;

        if (mission.Trigger == Trigger.DailyEventClear)
        {
            return claimed.Count(id => !missions[id].IsMain &&
                missions[id].EventPhaseGroupId == mission.ConditionId) >= mission.ConditionValue;
        }

        if (mission.Trigger == Trigger.EventPoint)
            return claimed.Sum(id => missions[id].PointValue) >= mission.ConditionValue;

        if (mission.Trigger == Trigger.UserLevel)
            return user.userPointData.UserLevel >= mission.ConditionValue;

        if (mission.Trigger == Trigger.CharacterLevelMax)
            return user.Characters.Any(character => character.Level >= mission.ConditionValue) ||
                LevelUp.GetRecordedHighestLevel(user, GameContext) >= mission.ConditionValue;

        if (mission.Trigger == Trigger.GachaCharacter)
            return user.GetGachaTotalCount() >= mission.ConditionValue;

        if (IsDayByDaySocialMission(mission))
            return true;

        var triggers = GameContext.Triggers.Where(trigger => trigger.UserId == user.ID &&
            trigger.Type == mission.Trigger);
        if (mission.ConditionId != 0)
            triggers = triggers.Where(trigger => trigger.ConditionId == mission.ConditionId);

        return mission.IsStack && !AliceDiaryProgress.UsesHighestValue(mission)
            ? triggers.Sum(trigger => (long)trigger.Value) >= mission.ConditionValue
            : triggers.Any(trigger => trigger.Value >= mission.ConditionValue);
    }
}
