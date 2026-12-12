using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Mission;

[GameRequest("/event/dailymission/obtainreward")]
public class ObtainDailyMissionReward : LobbyMessage
{
    private const bool BypassAliceDiaryPrerequisiteForTesting = true;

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
                if ((setting.OpenConditionDailyEventId != 0 && !IsDayUnlocked(state, mission)) ||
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
        return (BypassAliceDiaryPrerequisiteForTesting && setting.EventId == AliceDiaryProgress.EventId) ||
            setting.OpenConditionDailyEventId == 0 ||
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
            return user.Characters.Any(character => character.Level >= mission.ConditionValue);

        if (mission.Trigger == Trigger.GachaCharacter)
            return user.GetGachaTotalCount() >= mission.ConditionValue;

        var triggers = GameContext.Triggers.Where(trigger => trigger.UserId == user.ID &&
            trigger.Type == mission.Trigger);
        if (mission.ConditionId != 0)
            triggers = triggers.Where(trigger => trigger.ConditionId == mission.ConditionId);

        return mission.IsStack
            ? triggers.Sum(trigger => (long)trigger.Value) >= mission.ConditionValue
            : triggers.Any(trigger => trigger.Value >= mission.ConditionValue);
    }
}
