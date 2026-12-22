using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Minigame;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

internal static class EdenGame
{
    internal static RebuildEdenData State(User user)
    {
        var active = EventHelper.GetLobbyPrivateBannerData(user).Select(x => x.EventId).ToHashSet();
        var manager = GameData.Instance.EventRebuildEdenManagerTable.Values
            .Where(x => x.MinigameType == MiniGameSystemType.Normal)
            .OrderByDescending(x => GameData.Instance.eventManagers.TryGetValue(x.EventId, out var evt) &&
                (active.Contains(evt.Id) || active.Contains(evt.ParentsEventId) || active.Contains(evt.SetField)))
            .ThenByDescending(x => x.Id).FirstOrDefault()
            ?? throw new InvalidOperationException("No Rebuild Eden event configured.");
        if (!user.RebuildEdenDatas.TryGetValue(manager.Id, out var state))
            user.RebuildEdenDatas[manager.Id] = state = new RebuildEdenData();
        var missions = GameData.Instance.EventRebuildEdenMissionTable.Values.Where(x => x.EventGroup == manager.EventGroup);
        bool reset = state.LastDay != user.GetDateDay();
        foreach (var mission in missions)
        {
            if (!state.MissionDatas.TryGetValue(mission.Id, out var progress))
                state.MissionDatas[mission.Id] = progress = new RebuildEdenMissionData { MissionId = mission.Id };
            if (reset && mission.Type == EventRebuildEdenMissionCategory.Daily)
            {
                progress.Progress = 0;
                progress.VerifiedProgress = 0;
                progress.IsReceived = false;
            }
        }
        if (reset)
            state.DispatchPackets.Clear();
        state.LastDay = user.GetDateDay();
        return state;
    }

    internal static ResGetRebuildEdenData Get(User user)
    {
        var s = State(user);
        s.FirstEnteredAt ??= DateTime.UtcNow.ToTimestamp();
        if (s.LastEntryRecordedDay != s.LastDay)
        {
            s.LastEntryRecordedDay = s.LastDay;
            EdenActions.Advance(s, EventRebuildEdenMissionType.MinigameEnter);
        }
        var response = new ResGetRebuildEdenData
        {
            Data = MiniGameHelper.ToProto<NetRebuildEdenData, EdenData>(s.Data),
            LastUpdatedTime = s.LastUpdatedAt == 0 ? DateTime.UtcNow.ToTimestamp()
                : new DateTime(s.LastUpdatedAt, DateTimeKind.Utc).ToTimestamp()
        };
        foreach (var mission in s.MissionDatas.Values)
        {
            var configured = GameData.Instance.EventRebuildEdenMissionTable.GetValueOrDefault(mission.MissionId);
            if (configured == null) continue;
            var net = new NetRebuildEdenMissionData
            {
                MissionId = mission.MissionId,
                Progress = mission.IsReceived ? Math.Max(configured.TargetCount, mission.VerifiedProgress) : mission.VerifiedProgress,
                IsReceived = mission.IsReceived
            };
            if (configured.Type == EventRebuildEdenMissionCategory.Daily) response.DailyMissions.Add(net);
            else response.AchievementMissions.Add(net);
        }
        return response;
    }

    internal static ResSaveRebuildEdenData Save(User user, ReqSaveRebuildEdenData req)
    {
        var s = State(user);
        if (req.Data == null || req.Data.ClientSeq <= s.Data.ClientSeq)
            return new ResSaveRebuildEdenData { Result = MissionActionResult.Success };
        s.Data = MiniGameHelper.FromProto<EdenData, NetRebuildEdenData>(req.Data);

        s.LastUpdatedAt = DateTime.UtcNow.Ticks;
        return new ResSaveRebuildEdenData { Result = MissionActionResult.Success };
    }

    internal static NetRewardData Claim(User user, IEnumerable<int> ids, bool daily)
    {
        var s = State(user);
        var reward = new NetRewardData();
        foreach (int id in ids.Distinct())
        {
            var configured = GameData.Instance.EventRebuildEdenMissionTable.GetValueOrDefault(id);
            if (configured == null || (configured.Type == EventRebuildEdenMissionCategory.Daily) != daily ||
                !s.MissionDatas.TryGetValue(id, out var mission) || mission.IsReceived ||
                mission.VerifiedProgress < configured.TargetCount || GameData.Instance.GetRewardTableEntry(configured.RewardId) == null)
                continue;
            reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, configured.RewardId));
            mission.IsReceived = true;
        }
        return reward;
    }

    internal static bool Badge(User user)
    {
        var s = State(user);
        return s.MissionDatas.Values.Any(x => !x.IsReceived &&
            GameData.Instance.EventRebuildEdenMissionTable.TryGetValue(x.MissionId, out var record) &&
            x.VerifiedProgress >= record.TargetCount);
    }
}
