
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using Google.Protobuf.Collections;
using Google.Protobuf.WellKnownTypes;
using log4net;
using Newtonsoft.Json;
using static ResGetEventMissionClearList.Types;

namespace Phantom.Server.LobbyServer.Event.Mission;

public static class EventMissionHelper
{
    private static readonly ILog log = LogManager.GetLogger(typeof(EventMissionHelper));

    public static RepeatedField<NetEventMissionClearData> GetCleared(User user, int eventId)
    {
        lock (user)
            return ReadCleared(user, eventId);
    }

    private static RepeatedField<NetEventMissionClearData> ReadCleared(User user, int eventId)
    {
        var clearData = new RepeatedField<NetEventMissionClearData>();
        if (!user.EventMissionInfo.TryGetValue(eventId, out var userEvent)) return clearData;
        log.Debug($"GetClear UserEvent: {JsonConvert.SerializeObject(userEvent)}");
        int dateDay = GetDailyMissionDate();
        // Check if it's a new day, reset daily missions
        if (userEvent.LastDay != dateDay)
        {
            ResetUserDailyMission(user, eventId, dateDay);
        }

        foreach (var id in userEvent.DailyMissionIdList)
        {
            clearData.Add(new NetEventMissionClearData()
            {
                EventId = eventId,
                EventMissionId = id,
                CreatedAt = userEvent.LastDate
            });
        }

        foreach (var id in userEvent.MissionIdList)
        {
            clearData.Add(new NetEventMissionClearData()
            {
                EventId = eventId,
                EventMissionId = id,
                CreatedAt = userEvent.LastDate
            });
        }
        return clearData;
    }

    public static RepeatedField<NestEventMissionClear> GetClearedList(User user, RepeatedField<int> eventIds)
    {
        var clearDatas = new RepeatedField<NestEventMissionClear>();
        if (eventIds.Count == 0) return clearDatas;
        foreach (var eventId in eventIds)
        {
            var clearData = new NestEventMissionClear
            {
                EventId = eventId
            };
            clearData.EventMissionClearList.AddRange(GetCleared(user, eventId));
            clearDatas.Add(clearData);
        }

        return clearDatas;
    }


    /// <summary>
    /// Obtain reward for event mission
    /// </summary>
    /// <param name="user"></param>
    /// <param name="reward"></param>
    /// <param name="eventId"></param>
    /// <param name="missionIds"></param>
    /// <param name="timeStamp"></param>
    public static void ObtainReward(User user, ref NetRewardData reward, int eventId,
        RepeatedField<int> missionIds, Timestamp timeStamp)
    {
        lock (user)
        {
            var data = GameData.Instance;
            if (!data.eventManagers.ContainsKey(eventId))
                return;
            var state = GetUserEventMissionData(user, eventId);
            int dateDay = GetDailyMissionDate();
            if (state.LastDay != dateDay)
                ResetUserDailyMission(user, eventId, dateDay);
            var selected = data.eventManagers[eventId];
            int parentId = selected.ParentsEventId > 0 ? selected.ParentsEventId :
                selected.SetField > 0 ? selected.SetField : eventId;
            var family = data.eventManagers.Values.Where(x => x.Id == parentId ||
                x.ParentsEventId == parentId || x.SetField == parentId).Select(x => x.Id).ToHashSet();
            family.Add(eventId);
            var groups = data.EventStoryTable.Values.Where(x => family.Contains(x.EventId))
                .Select(x => x.MissionGroup)
                .Concat(data.EventFieldTable.Values.Where(x => family.Contains(x.EventId))
                    .Select(x => x.EventMissionGroup))
                .Append(eventId).Where(x => x > 0).ToHashSet();
            var categories = data.EventMissionCategoryTable.Values.Where(x => groups.Contains(x.Group))
                .GroupBy(x => x.MissionListGroup).ToDictionary(x => x.Key, x => x.First());
            if (missionIds.Any(id => data.EventMissionListTable.TryGetValue(id, out var mission) &&
                (mission.Trigger is Trigger.EventMPDRewardCheck or Trigger.SendFriendShipPoint)))
                JsonDb.SyncDailyMissionActivity(user);

            using var context = GameContext.CreateNew();
            foreach (int id in missionIds.Distinct())
            {
                if (state.MissionIdList.Contains(id) || state.DailyMissionIdList.Contains(id) ||
                    !data.EventMissionListTable.TryGetValue(id, out var mission) ||
                    !categories.TryGetValue(mission.Group, out var category))
                    continue;
                bool daily = category.InitType == EventMissionInitType.Daily;
                var triggers = context.Triggers.Where(x => x.UserId == user.ID && x.Type == mission.Trigger);
                if (mission.ConditionId != 0 ||
                    mission.Trigger is Trigger.EventMPDRewardCheck or Trigger.SendFriendShipPoint)
                    triggers = triggers.Where(x => x.ConditionId == mission.ConditionId);
                if (daily)
                {
                    var start = JsonDb.GetDailyMissionStart(DateTime.UtcNow);
                    long ticks = TriggerModelNew.GetStoredTimestamp(start);
                    triggers = triggers.Where(x => x.CreatedAt >= ticks);
                }
                long progress = mission.Trigger switch
                {
                    Trigger.UserLevel => user.userPointData.UserLevel,
                    Trigger.MissionClearEvent => state.MissionIdList.Concat(state.DailyMissionIdList)
                        .Count(claim => data.EventMissionListTable.TryGetValue(claim, out var record) &&
                            record.Group == mission.ConditionId),
                    _ => mission.IsStack
                        ? triggers.Select(x => (long)x.Value).AsEnumerable().Sum()
                        : triggers.Select(x => (long)x.Value).AsEnumerable().DefaultIfEmpty().Max()
                };
                if (progress < mission.ConditionValue)
                    continue;
                var configuredReward = mission.RewardId > 0 ? data.GetRewardTableEntry(mission.RewardId) : null;
                if (mission.RewardId > 0 && configuredReward == null)
                    continue;
                if (configuredReward != null)
                    reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, configuredReward));
                (daily ? state.DailyMissionIdList : state.MissionIdList).Add(id);
                state.LastDate = DateTime.UtcNow.Ticks;
                user.AddTrigger(Trigger.MissionClearEvent, 1, mission.Group);
                if (mission.RewardPointValue > 0)
                    user.AddTrigger(Trigger.PointRewardEvent, mission.RewardPointValue, mission.Group);
                JsonDb.Save();
            }
        }
    }

    private static int GetDailyMissionDate()
    {
        var date = User.GetDailyMissionDay(DateTime.UtcNow);
        return date.Year * 10000 + date.Month * 100 + date.Day;
    }

    private static void ResetUserDailyMission(User user, int eventId, int dateDay)
    {
        if (!user.EventMissionInfo.TryGetValue(eventId, out var userEvent)) return;
        if (userEvent.LastDay == dateDay) return;
        user.EventMissionInfo[eventId].DailyMissionIdList = [];
        user.EventMissionInfo[eventId].LastDay = dateDay;
        JsonDb.Save();
    }

    /// <summary>
    /// Get user event mission data, if not exists, create a new one
    /// </summary>
    /// <param name="user">User</param>
    /// <param name="eventId">EventId</param>
    /// <returns>EventMissionData</returns>
    private static EventMissionData GetUserEventMissionData(User user, int eventId)
    {
        // Get user event mission data, if not exists, create a new one
        if (!user.EventMissionInfo.TryGetValue(eventId, out var userEvent))
        {
            userEvent = new EventMissionData();
            user.EventMissionInfo.Add(eventId, userEvent);
        }
        return userEvent;
    }
}
