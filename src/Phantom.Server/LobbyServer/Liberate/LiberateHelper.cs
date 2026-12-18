using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;

namespace Phantom.Server.LobbyServer.Liberate;

internal static class LiberateHelper
{
    private static GameData Data => GameData.Instance;

    internal static bool IsTypeOpen(User user, LiberateTypeRecord type) =>
        !type.IsHidden && (type.TypeOpenCondition switch
        {
            TypeOpenCondition.None => true,
            TypeOpenCondition.ClearGetCharacterMission => user.LiberateDatas.Values.Count(progress =>
                progress.IsCompleted &&
                Data.LiberateCharacterTable.TryGetValue(progress.CharacterId, out var character) &&
                character.TypeGroupId == type.TypeOpenConditionId) >= Math.Max(1, type.TypeOpenConditionValue),
            _ => false
        });

    internal static LiberateMissionGroupRecord[] Steps(LiberateCharacterRecord character) =>
        Data.LiberateMissionGroupTable.Values.Where(x => x.MissionStepGroup == character.MissionStepGroup)
            .OrderBy(x => x.MissionStep).ToArray();

    internal static DateTime DailyStart(DateTime now)
    {
        int resetHour = JsonDb.Instance.ResetHourUtcTime;
        return now.AddHours(-resetHour).Date.AddHours(resetHour);
    }

    private static DateTime PeriodEnd(LiberateCharacterRecord character, DateTime now)
    {
        var day = DailyStart(now);
        return character.MissionRenewType switch
        {
            ResetType.Daily => day.AddDays(1),
            ResetType.Weekly => User.GetWeeklyMissionResetTime(now).AddDays(7),
            _ => DateTime.MaxValue
        };
    }

    internal static bool Refresh(NetLiberateData progress, DateTime now)
    {
        if (progress.IsCompleted || !Data.LiberateCharacterTable.TryGetValue(progress.CharacterId, out var character))
            return false;

        var step = Steps(character).FirstOrDefault(x => x.MissionStep == progress.Step);
        if (step is null)
            return false;

        if (progress.MissionData.Count > 0)
        {
            var created = progress.MissionData[0].CreatedAt;
            if (created > 0 && created <= now.Ticks &&
                PeriodEnd(character, new DateTime(created, DateTimeKind.Utc)) > now)
                return false;
        }

        if (!SetMissions(progress, character, step, now, keepRewarded: false))
            return false;

        progress.RewardedCount = 0;
        return true;
    }

    internal static bool SetMissions(NetLiberateData progress, LiberateCharacterRecord character,
        LiberateMissionGroupRecord step, DateTime now, bool keepRewarded)
    {
        var groups = Data.LiberateMissionTable.Values.Where(x => x.GroupId == step.DefaultMissionGroupId)
            .GroupBy(x => x.SubGroupId).ToArray();
        if (groups.Length == 0)
            return false;

        var rewarded = keepRewarded
            ? progress.MissionData.Where(x => x.MissionState == LiberateMissionState.Rewarded)
                .ToDictionary(x => x.Id)
            : new Dictionary<long, NetLiberateMissionData>();
        var selected = groups[Random.Shared.Next(groups.Length)].OrderBy(x => x.Id).ToArray();
        var missions = selected.Select((mission, index) => rewarded.GetValueOrDefault(index + 1L) ??
            CreateMission(character, index + 1, mission.Id, now)).ToList();
        missions.AddRange(rewarded.Values.Where(x => x.Id > selected.Length));
        progress.MissionData.Clear();
        progress.MissionData.AddRange(missions);
        return true;
    }

    internal static NetLiberateMissionData CreateMission(LiberateCharacterRecord character, long slot, int missionId,
        DateTime now) => new()
    {
        Id = slot,
        MissionTid = missionId,
        LiberateCharacterId = character.Id,
        MissionState = LiberateMissionState.Running,
        CreatedAt = now.Ticks,
        ReceivedAt = now.Ticks,
        TriggerStartAt = now.Ticks,
        TriggerEndAt = PeriodEnd(character, now).Ticks
    };

    internal static bool CanCompleteEpisode(User user, string scenarioId)
    {
        var episode = Data.LiberateAttractiveEpisodeTable.Values.FirstOrDefault(x =>
            x.AttractiveScenarioGroupId == scenarioId);
        if (episode is null)
            return true;

        var character = Data.LiberateCharacterTable.Values.FirstOrDefault(x =>
            x.CharacterNameCode == episode.NameCode);
        if (character is null || !user.LiberateDatas.TryGetValue(character.Id, out var progress) ||
            (!string.IsNullOrEmpty(episode.ConditionScenarioGroupId) &&
             !user.CompletedScenarios.Contains(episode.ConditionScenarioGroupId)))
            return false;

        if (character.ScenarioId == scenarioId)
            return true;

        var step = Steps(character).FirstOrDefault(x => x.ScenarioId == scenarioId);
        return step is not null && (progress.IsCompleted || progress.Step > step.MissionStep ||
            (progress.Step == step.MissionStep && progress.ProgressPoint >= step.StepUpExp));
    }

    internal static bool CompleteSocialPointMissions(NetLiberateData progress)
    {
        if (progress.IsCompleted ||
            !Data.LiberateCharacterTable.TryGetValue(progress.CharacterId, out var character))
            return false;

        bool changed = false;
        foreach (var mission in progress.MissionData)
        {
            if (character.MissionMaxClearAmount > 0 && progress.RewardedCount >= character.MissionMaxClearAmount)
                break;

            if (mission.MissionState != LiberateMissionState.Running ||
                !Data.LiberateMissionTable.TryGetValue(mission.MissionTid, out var definition) ||
                (definition.Trigger != Trigger.GetFriendShipPoint &&
                 definition.Trigger != Trigger.SendFriendShipPoint))
                continue;

            AwardMission(progress, mission, definition);
            changed = true;
        }

        return changed;
    }

    internal static void AwardMission(NetLiberateData progress, NetLiberateMissionData mission,
        LiberateMissionRecord definition)
    {
        mission.MissionState = LiberateMissionState.Rewarded;
        progress.ProgressPoint += definition.MissionPointValue;
        progress.RewardedCount++;
    }

    internal static bool HasMissionProgress(GameContext context, User user, NetLiberateMissionData state,
        LiberateMissionRecord mission, DateTime now)
    {
        if (mission.ConditionValue <= 0)
            return true;
        if (mission.Trigger == Trigger.None || state.TriggerStartAt <= 0 || state.TriggerStartAt > now.Ticks)
            return false;

        long start = TriggerModelNew.GetStoredTimestamp(new DateTime(state.TriggerStartAt, DateTimeKind.Utc));
        long end = TriggerModelNew.GetStoredTimestamp(now);
        // The plain GachaCharacter counter can include imported historic pulls.
        var trigger = mission.Trigger == Trigger.GachaCharacter ? TriggerModelNew.RecordedRecruitment : mission.Trigger;
        return context.Triggers.Where(x => x.UserId == user.ID && x.Type == trigger &&
                x.CreatedAt >= start && x.CreatedAt <= end &&
                (mission.ConditionId == 0 || x.ConditionId == mission.ConditionId))
            .Sum(x => (long)x.Value) >= mission.ConditionValue;
    }
}
