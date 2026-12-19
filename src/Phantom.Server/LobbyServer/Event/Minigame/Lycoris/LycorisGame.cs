using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using System.Numerics;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

internal static class LycorisGame
{
    internal static LycorisState State(User user, int eventId)
    {
        if (!GameData.Instance.EventLycorisMiniGameManagerTable.Values.Any(x => x.EventId == eventId))
            throw new InvalidOperationException("Unknown Lycoris event.");
        if (!user.LycorisEvents.TryGetValue(eventId, out var state))
            user.LycorisEvents[eventId] = state = new LycorisState();
        if (state.Day != user.GetDateDay())
        {
            state.Day = user.GetDateDay();
            state.Daily = new NetMiniGameLycorisDailyTask();
        }
        return state;
    }

    internal static ResMiniGameLycorisDataInfo Get(User user, int eventId)
    {
        var s = State(user, eventId);
        var response = new ResMiniGameLycorisDataInfo
        {
            BaseData = s.Balance.Clone(), DailyTask = s.Daily.Clone(),
            Skills = Skills(s), SkillLevelMaxSum = s.MaxSkillLevels
        };
        response.Missions.AddRange(s.Missions.Values.Select(x => x.Clone()));
        response.Tasks.AddRange(GameData.Instance.EventLycorisMiniGameTaskTable.Values
            .Where(x => x.EventId == eventId).Select(x =>
                new NetMiniGameLycorisTask { TaskId = x.Id, IsReceived = s.ClaimedTasks.Contains(x.Id) }));
        response.HasEverEnteredMissionIdList.AddRange(s.Entered);
        return response;
    }

    private static NetMiniGameLycorisSkill Skills(LycorisState s) => new()
    {
        SkillIdOne = s.SkillIds.GetValueOrDefault(0),
        SkillIdTwo = s.SkillIds.GetValueOrDefault(1),
        SkillIdThree = s.SkillIds.GetValueOrDefault(2)
    };

    internal static ResEnterMiniGameLycorisMission Enter(User user, int missionId)
    {
        var mission = GameData.Instance.EventLycorisMiniGameMissionTable.GetValueOrDefault(missionId)
            ?? throw new InvalidOperationException("Unknown mission.");
        var s = State(user, mission.EventId);
        if (mission.StageOpenClearedMission > 0 && !s.Missions.ContainsKey(mission.StageOpenClearedMission))
            throw new InvalidOperationException("Clear the previous mission first.");
        s.ActiveMission = missionId;
        s.Entered.Add(missionId);
        s.Daily.IsFinished = true;
        var response = new ResEnterMiniGameLycorisMission { DailyTask = s.Daily.Clone() };
        response.HasEverEnteredMissionIdList.AddRange(s.Entered);
        return response;
    }

    internal static ResClearMiniGameLycorisMission Clear(User user, ReqClearMiniGameLycorisMission req)
    {
        var s = State(user, req.EventId);
        var mission = GameData.Instance.EventLycorisMiniGameMissionTable.GetValueOrDefault(req.MissionId);
        var response = new ResClearMiniGameLycorisMission { Reward = new NetMiniGameLycorisData() };
        if (mission == null || mission.EventId != req.EventId || s.ActiveMission != req.MissionId ||
            req.Score < 0 || req.Perfect < 0 || req.Great < 0 || req.Good < 0 || req.Miss < 0 || req.Combo < 0)
            return response;
        s.ActiveMission = 0;
        if (!req.IsSuccess || req.IsManualExit)
            return response;
        var difficulty = GameData.Instance.EventLycorisMiniGameDifficultyTable.GetValueOrDefault(mission.Difficulty);
        long notes = (long)req.Perfect + req.Great + req.Good + req.Miss;
        double accuracy = difficulty == null || notes == 0 || difficulty.PerfectScore <= 0 ? 0 :
            100.0 * ((long)req.Perfect * difficulty.PerfectScore + (long)req.Great * difficulty.GreatScore +
                (long)req.Good * difficulty.GoodScore) / (notes * difficulty.PerfectScore);
        int stars = 0;
        for (int i = 0; i < mission._3star.Count && i < 3; i++)
        {
            var condition = GameData.Instance.EventLycorisMiniGame3StarTable.GetValueOrDefault(mission._3star[i]);
            bool complete = condition != null && (condition.ConditionType switch
            {
                Lycoris3StarConditionType.Complete => true,
                Lycoris3StarConditionType.Accuracy => accuracy >= condition.ConditionValue,
                Lycoris3StarConditionType.ComboCount => req.Combo >= condition.ConditionValue,
                Lycoris3StarConditionType.Score => req.Score >= condition.ConditionValue,
                _ => false
            });
            if (complete) stars |= 1 << i;
        }
        bool first = !s.Missions.TryGetValue(req.MissionId, out var previous);
        var record = new NetMiniGameLycorisMission
        {
            MissionId = req.MissionId, StarMask = stars | (previous?.StarMask ?? 0),
            Score = req.Score, Perfect = req.Perfect, Great = req.Great, Good = req.Good,
            Miss = req.Miss, Combo = req.Combo, EntryMask = req.EntryMask,
            EntryMaxNum = BitOperations.PopCount((uint)req.EntryMask)
        };
        if (previous != null && previous.Score > record.Score)
        {
            previous.StarMask |= stars;
            record = previous;
        }
        s.Missions[req.MissionId] = record;
        if (first) response.Reward.Core = mission.FirstClearReward;
        response.Reward.Gold = mission.SecondClearReward;
        s.Balance.Core = checked(s.Balance.Core + response.Reward.Core);
        s.Balance.Gold = checked(s.Balance.Gold + response.Reward.Gold);
        response.Mission = record.Clone();
        return response;
    }

    internal static ResMiniGameLycorisDailyTaskReceive Daily(User user, int eventId)
    {
        var s = State(user, eventId);
        var reward = new NetRewardData();
        if (s.Daily.IsFinished && !s.Daily.IsReceived)
        {
            var manager = GameData.Instance.EventLycorisMiniGameManagerTable.Values.First(x => x.EventId == eventId);
            reward = RewardUtils.RegisterRewardsForUser(user, manager.DailyRewardId);
            s.Daily.IsReceived = true;
        }
        return new ResMiniGameLycorisDailyTaskReceive { DailyTask = s.Daily.Clone(), Reward = reward };
    }

    internal static ResMiniGameLycorisUpgradeSkill Upgrade(User user, int eventId, int skillId)
    {
        var s = State(user, eventId);
        var skill = GameData.Instance.EventLycorisMiniGameDevelopTable.GetValueOrDefault(skillId);
        if (skill == null || skill.EventId != eventId)
            throw new InvalidOperationException("Unknown skill.");
        int group = (int)skill.Group;
        var current = GameData.Instance.EventLycorisMiniGameDevelopTable.GetValueOrDefault(s.SkillIds.GetValueOrDefault(group));
        if (skill.DevelopLevel != (current?.DevelopLevel ?? -1) + 1 ||
            s.Balance.Core < skill.UseCore || s.Balance.Gold < skill.UseMoney)
            throw new InvalidOperationException("Skill requirements not met.");
        s.Balance.Core -= skill.UseCore;
        s.Balance.Gold -= skill.UseMoney;
        s.SkillIds[group] = skill.Id;
        s.SpentCore += skill.UseCore;
        s.SpentGold += skill.UseMoney;
        int levels = s.SkillIds.Values.Sum(id =>
            GameData.Instance.EventLycorisMiniGameDevelopTable[id].DevelopLevel + 1);
        s.MaxSkillLevels = Math.Max(s.MaxSkillLevels, levels);
        return new ResMiniGameLycorisUpgradeSkill
        { Skill = Skills(s), BaseData = s.Balance.Clone(), SkillLevelMaxSum = s.MaxSkillLevels };
    }

    internal static ResMiniGameLycorisResetSkill Reset(User user, int eventId)
    {
        var s = State(user, eventId);
        s.Balance.Core = checked(s.Balance.Core + s.SpentCore);
        s.Balance.Gold = checked(s.Balance.Gold + s.SpentGold);
        s.SpentCore = s.SpentGold = 0;
        s.SkillIds.Clear();
        return new ResMiniGameLycorisResetSkill { BaseData = s.Balance.Clone() };
    }

    internal static ResMiniGameLycorisReceiveTaskReward Tasks(User user, ReqMiniGameLycorisReceiveTaskReward req)
    {
        var s = State(user, req.EventId);
        var response = new ResMiniGameLycorisReceiveTaskReward { Reward = new NetRewardData() };
        foreach (int id in req.TaskIds.Distinct())
        {
            var task = GameData.Instance.EventLycorisMiniGameTaskTable.GetValueOrDefault(id);
            if (task == null || task.EventId != req.EventId || s.ClaimedTasks.Contains(id)) continue;
            bool complete = (task.TriggerType switch
            {
                LycorisTriggerType.StarType => s.Missions.TryGetValue(task.TriggerParamOne, out var mission) &&
                    BitOperations.PopCount((uint)mission.StarMask) >= task.TriggerParamTwo,
                LycorisTriggerType.MaxSumSkillLevelType => s.MaxSkillLevels >= task.TriggerParamTwo,
                LycorisTriggerType.PlayStageType => s.Entered.Contains(task.TriggerParamTwo),
                LycorisTriggerType.CountClearTask => s.ClaimedTasks.Count >= task.TriggerParamTwo,
                _ => false
            });
            if (!complete || GameData.Instance.GetRewardTableEntry(task.RewardId) == null) continue;
            response.Reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, task.RewardId));
            s.ClaimedTasks.Add(id);
        }
        response.Tasks.AddRange(GameData.Instance.EventLycorisMiniGameTaskTable.Values
            .Where(x => x.EventId == req.EventId).Select(x =>
                new NetMiniGameLycorisTask { TaskId = x.Id, IsReceived = s.ClaimedTasks.Contains(x.Id) }));
        return response;
    }

    internal static ResGetMiniGameLycorisRanking Ranking(User user, int eventId)
    {
        var response = new ResGetMiniGameLycorisRanking();
        var members = JsonDb.Instance.Users.Where(x => user.Guild.guildId > 0 &&
            x.Guild.guildId == user.Guild.guildId && x.LycorisEvents.ContainsKey(eventId))
            .Select(x => (User: x, Score: x.LycorisEvents[eventId].Missions.Values.Sum(m => m.Score)))
            .OrderByDescending(x => x.Score).ThenBy(x => x.User.ID).ToList();
        for (int i = 0; i < members.Count; i++)
        {
            var entry = new NetMiniGameLycorisRankingData
            {
                Rank = i + 1, Score = members[i].Score,
                User = LobbyHandler.CreateWholeUserDataFromDbUser(members[i].User.ID)
            };
            response.GuildRankingList.Add(entry);
            if (members[i].User.ID == user.ID) response.UserGuildRanking = entry;
        }
        return response;
    }
}
