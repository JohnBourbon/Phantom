using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Guild;
using Phantom.Server.Models;
using Phantom.Server.Protos.RaidRush;
using Phantom.Server.Services;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event;

internal static class RaidRushService
{
    internal static RaidRushManagerRecord? Manager =>
        GameData.Instance.RaidRushManagers.GetValueOrDefault(RaidRushNavigation.ManagerId);

    internal static RaidRushBattleManagerRecord? BattleManager => Manager is { } manager
        ? GameData.Instance.RaidRushBattleManagers.GetValueOrDefault(manager.BattleManagerId)
        : null;

    internal static RaidRushBattlePresetRecord[] Presets => BattleManager is { } battle
        ? GameData.Instance.RaidRushPresets.Values.Where(preset => preset.PresetGroupId == battle.MonsterPreset)
            .OrderBy(preset => preset.Id).ToArray()
        : [];

    internal static bool IsPlayable(DateTime now) => RaidRushNavigation.IsOpen(now) &&
        Manager?.EventId == RaidRushNavigation.EventId && Presets.Length != 0;

    internal static bool AcceptsBattle(int managerId) =>
        managerId == RaidRushNavigation.ManagerId && IsPlayable(DateTime.UtcNow);

    internal static RaidRushSeasonState? Find(User user) =>
        user.RaidRushSeasons.GetValueOrDefault(RaidRushNavigation.EventId);

    // Call while holding the user lock.
    internal static RaidRushSeasonState GetState(User user)
    {
        if (Find(user) is { } state)
            return state;
        state = new();
        user.RaidRushSeasons.Add(RaidRushNavigation.EventId, state);
        return state;
    }

    internal static NetRaidRushElementData[] Elements(RaidRushSeasonState? state) => Presets
        .GroupBy(preset => preset.ElementId)
        .Select(group => new NetRaidRushElementData
        {
            ElementId = group.Key,
            BestRushPoint = group.Max(preset => state?.BossResults.GetValueOrDefault(preset.Id)?.Points ?? 0)
        }).ToArray();

    internal static RaidRushMissionProgress Mission(RaidRushSeasonState? state) => new()
    {
        MissionProgress = Elements(state).Sum(element => element.BestRushPoint),
        MissionRewardReceivedStep = state?.ClaimedRewardStep ?? 0
    };

    internal static RaidRushAchievementRecord[] AvailableRewards(RaidRushMissionProgress mission) =>
        BattleManager is { } manager
            ? GameData.Instance.RaidRushAchievements.Values
                .Where(reward => reward.PresetGroupId == manager.AchievementPreset &&
                    reward.ConditionRushPoint <= mission.MissionProgress && reward.Step > mission.MissionRewardReceivedStep)
                .OrderBy(reward => reward.Step).ToArray()
            : [];

    internal static NetRewardData? ClaimAchievements(User user, RaidRushSeasonState state)
    {
        var steps = AvailableRewards(Mission(state));
        if (steps.Length == 0)
            return null;

        var rewards = steps.Select(step => GameData.Instance.GetRewardTableEntry(step.RewardId)).ToArray();
        if (rewards.Any(reward => reward == null))
            return null;

        var result = RewardUtils.RegisterRewardsForUser(user, new RewardRecord
        {
            UserExp = rewards.Sum(reward => reward!.UserExp),
            Rewards = rewards.SelectMany(reward => reward!.Rewards ?? []).ToArray()
        });
        state.ClaimedRewardStep = steps[^1].Step;
        JsonDb.Save();
        return result;
    }

    internal static NetRaidRushTrophyData[] Trophies(RaidRushSeasonState? state)
    {
        if (Manager is not { } manager ||
            !GameData.Instance.RaidRushTrophyManagers.TryGetValue(manager.TrophyManagerId, out var trophies))
            return [];

        return Elements(state).Select(element =>
        {
            var rank = GameData.Instance.RaidRushTrophies.Values
                .Where(trophy => trophy.TrophyGroupId == trophies.TrophyGroupId &&
                    trophy.ElementId == element.ElementId && trophy.ConditionRushPoint <= element.BestRushPoint)
                .MinBy(trophy => trophy.Rank)?.Rank ?? 0;
            int? confirmed = state?.ConfirmedMedalRanks.TryGetValue(element.ElementId, out var seen) == true
                ? seen : null;
            var result = new NetRaidRushTrophyData
            {
                ElementId = element.ElementId,
                Rank = rank,
                RushPoint = element.BestRushPoint,
                IsNewInProfile = element.BestRushPoint > 0 && (confirmed == null || rank < confirmed)
            };
            if (confirmed is { } confirmedRank)
                result.ConfirmedRank = confirmedRank;
            return result;
        }).ToArray();
    }

    internal static RaidRushProfileFields ProfileMedals(RaidRushSeasonState? state)
    {
        var fields = new RaidRushProfileFields();
        if (state == null)
            return fields;

        var medals = new RaidRushTrophyProfileTotalData { RaidRushManagerId = RaidRushNavigation.ManagerId };
        medals.RaidRushTrophyProfileDataList.AddRange(Trophies(state)
            .Where(trophy => trophy.RushPoint > 0 && trophy.Rank is >= 1 and <= 3)
            .Select(trophy => new RaidRushTrophyProfileData
            {
                ElementId = trophy.ElementId, Rank = trophy.Rank, IsNew = trophy.IsNewInProfile
            }));
        if (medals.RaidRushTrophyProfileDataList.Count > 0)
            fields.RaidRushTrophyProfileTotalDataList.Add(medals);
        return fields;
    }

    internal static RaidRushCurrentGuild CurrentGuild(User user, GuildDetails? guild)
    {
        var info = new RaidRushCurrentGuild();
        if (guild != null)
        {
            info.CurrentGsn = guild.Number;
            info.IsMasterOrManager = guild.Members.Any(member =>
                member.UserId == user.ID && member.Role is GuildRole.Leader or GuildRole.Officer);
        }
        return info;
    }

    internal static (GuildDetails Guild, Dictionary<int, int> Scores)[] UnionScores()
    {
        var guilds = GuildService.GetRaidRushGuilds();
        var users = JsonDb.Instance.Users.ToDictionary(user => user.ID);
        var scores = new List<(GuildDetails Guild, Dictionary<int, int> Scores)>();
        foreach (var guild in guilds)
        {
            var points = new Dictionary<int, int>();
            foreach (var member in guild.Members)
            {
                if (!users.TryGetValue(member.UserId, out var user))
                    continue;
                lock (user)
                {
                    if (Find(user) is not { } state)
                        continue;
                    foreach (var (id, result) in state.BossResults)
                        if (result.GuildNumber == guild.Number)
                            points[id] = (int)Math.Min(int.MaxValue, (long)points.GetValueOrDefault(id) + result.Points);
                }
            }
            scores.Add((guild, points));
        }
        return scores.ToArray();
    }

    internal static (GuildDetails Guild, int Points)[] Standings(
        (GuildDetails Guild, Dictionary<int, int> Scores)[] unions, int? presetId = null) =>
        unions.Select(row =>
        {
            int selected = presetId ?? RankingPreset(row.Guild);
            int points = selected > 0 ? row.Scores.GetValueOrDefault(selected) : row.Scores.Values.DefaultIfEmpty().Max();
            return (row.Guild, Points: points);
        }).OrderByDescending(row => row.Points).ThenBy(row => row.Guild.Number).ToArray();

    internal static NetRaidRushUnionRankingData RankingRow(GuildDetails guild, int ranking, int points, int participants)
    {
        var rankGroup = BattleManager?.RankPreset;
        int percentile = participants > 0 ? (int)Math.Ceiling(100.0 * ranking / participants) : 0;
        var tier = GameData.Instance.RaidRushUnionRanks.Values
            .Where(tier => tier.PresetGroupId == rankGroup && ranking > 0)
            .Where(tier => tier.GrantType switch
            {
                1 => ranking >= tier.MinRank && ranking <= tier.MaxRank,
                2 => percentile >= tier.MinRank && percentile <= tier.MaxRank,
                _ => false
            }).OrderBy(tier => tier.Priority).FirstOrDefault();
        return new NetRaidRushUnionRankingData
        {
            GuildData = GuildResponse.CreateSummary(guild).ToByteString(),
            Ranking = ranking,
            TotalRushPoint = points,
            UnionRankId = tier?.Id ?? 0
        };
    }

    internal static int RankingPreset(GuildDetails? guild) =>
        guild == null ? 0 : JsonDb.Instance.RaidRushRankingPresets
            .GetValueOrDefault(RaidRushNavigation.EventId)?.GetValueOrDefault(guild.Number) is > 0 and var selected
            ? selected : Presets.FirstOrDefault()?.Id ?? 0;

    internal static bool CanRunTeam(User user, NetTeamData team, RaidRushAttempt attempt)
    {
        var available = user.Characters.Select(character => (long)character.Csn).ToHashSet();
        var members = Characters(team).ToArray();
        var used = UsedCharacters(attempt);
        return members.Length > 0 && members.Distinct().Count() == members.Length &&
            members.All(member => available.Contains(member) && !used.Contains(member));
    }

    internal static HashSet<long> UsedCharacters(RaidRushAttempt attempt) => attempt.Teams
        .Where(team => attempt.Results.Any(result => result.TeamNumber == team.TeamNumber))
        .SelectMany(Characters)
        .ToHashSet();

    internal static IEnumerable<long> Characters(NetTeamData team) => team.Slots
        .Where(slot => slot.ValueType == 0 && slot.Value > 0).Select(slot => slot.Value);

    internal static void Finish(RaidRushSeasonState state, RaidRushAttempt attempt)
    {
        if (attempt.Results.Count > 0)
        {
            var result = new RaidRushBossResult(attempt.Results.Sum(run => run.Damage),
                attempt.Results.Sum(run => run.Points), [.. attempt.Results], attempt.GuildNumber);
            var previous = state.BossResults.GetValueOrDefault(attempt.PresetId);
            if (previous == null || result.Points > previous.Points ||
                (result.Points == previous.Points && result.Damage > previous.Damage))
                state.BossResults[attempt.PresetId] = result;
            state.LastCompletedAttempt = attempt;
            state.LatestResults[attempt.PresetId] = [.. attempt.Results];
        }
        state.Attempt = null;
    }
}
