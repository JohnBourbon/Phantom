using Google.Protobuf;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Protos.RaidRush;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Event;

internal static class RaidRushBattle
{
    internal const int MaxTeams = 5;

    internal static IReadOnlyList<NetTeamData> Teams(User user, int presetId) =>
        RaidRushService.Find(user)?.BossTeams.GetValueOrDefault(presetId)
        ?? user.UserTeams.GetValueOrDefault(RaidRushNavigation.TeamType)?.Teams.ToList() ?? [];

    internal static void SaveTeams(User user, int presetId, IEnumerable<NetTeamData> updates)
    {
        var state = RaidRushService.GetState(user);
        var teams = Teams(user, presetId).ToDictionary(team => team.TeamNumber, team => team.Clone());
        foreach (var team in updates.Where(team => team.TeamNumber is >= 1 and <= MaxTeams))
            teams[team.TeamNumber] = team.Clone();
        state.BossTeams[presetId] = teams.Values.OrderBy(team => team.TeamNumber).ToList();
    }

    // Open loads records selected in the rematch dialog. The remaining squads are played normally.
    internal static RaidRushAttempt? TryOpen(User user, int presetId, IReadOnlyList<int> selected, long guildNumber)
    {
        if (!RaidRushService.Presets.Any(preset => preset.Id == presetId) || selected.Count >= MaxTeams ||
            selected.Any(team => team is < 1 or > MaxTeams) || selected.Distinct().Count() != selected.Count)
            return null;

        var state = RaidRushService.Find(user);
        var existing = state?.Attempt;
        if (existing?.PresetId == presetId && (existing.PendingTeam != null || existing.Results.Count > 0))
            return existing;
        if (existing?.PendingTeam != null)
            return null;

        var attempt = new RaidRushAttempt { PresetId = presetId, GuildNumber = guildNumber, StartedFromEnter = true };
        var best = state?.BossResults.GetValueOrDefault(presetId);
        foreach (int number in selected)
        {
            var record = best?.Results.FirstOrDefault(result => result.TeamNumber == number);
            if (record == null || record.Members.Count == 0)
                return null;

            var savedTeam = new NetTeamData { TeamNumber = number };
            foreach (var member in record.Members)
            {
                // Records from builds before CSNs were saved can still be loaded when the roster identifies them.
                var character = member.Csn > 0
                    ? user.GetCharacterBySerialNumber(member.Csn)
                    : user.Characters.FirstOrDefault(candidate => candidate.Tid == member.Tid);
                if (character == null || character.Tid != member.Tid)
                    return null;
                savedTeam.Slots.Add(new NetTeamSlot { Slot = member.Slot, Value = character.Csn });
            }
            if (!RaidRushService.CanRunTeam(user, savedTeam, attempt))
                return null;
            attempt.Teams.Add(savedTeam);
            attempt.Results.Add(record);
        }

        state ??= RaidRushService.GetState(user);
        if (existing != null)
            RaidRushService.Finish(state, existing);
        state.Attempt = attempt;
        return attempt;
    }

    // Start Battle on 155 calls enter directly. Open remains available for clients that stage all teams first.
    internal static RaidRushAttempt? TryEnter(User user, int presetId, int teamNumber, long guildNumber)
    {
        if (teamNumber is < 1 or > MaxTeams || !RaidRushService.Presets.Any(preset => preset.Id == presetId))
            return null;

        var existing = RaidRushService.Find(user)?.Attempt;
        var attempt = existing?.PresetId == presetId ? existing : null;
        if (existing?.PendingTeam != null && (attempt == null || attempt.PendingTeam != teamNumber))
            return null;

        var team = attempt?.Teams.FirstOrDefault(team => team.TeamNumber == teamNumber);
        if (attempt == null || (attempt.StartedFromEnter && attempt.PendingTeam == null))
            team = Teams(user, presetId).FirstOrDefault(team => team.TeamNumber == teamNumber);

        attempt ??= new RaidRushAttempt { PresetId = presetId, GuildNumber = guildNumber, StartedFromEnter = true };
        if (team == null || attempt.Results.Any(run => run.TeamNumber == teamNumber) ||
            !RaidRushService.CanRunTeam(user, team, attempt))
            return null;

        var state = RaidRushService.GetState(user);
        if (existing != null && existing != attempt)
            RaidRushService.Finish(state, existing);
        if (attempt.StartedFromEnter && attempt.PendingTeam == null)
        {
            attempt.Teams.RemoveAll(entry => entry.TeamNumber == teamNumber);
            attempt.Teams.Add(team.Clone());
        }
        attempt.PendingTeam = teamNumber;
        attempt.LastQuitTeam = null;
        state.Attempt = attempt;
        return attempt;
    }

    internal static ResGetRaidRushSingleRaidData GetStatus(RaidRushAttempt? attempt, int presetId)
    {
        var response = new ResGetRaidRushSingleRaidData { JoinData = new() };
        if (attempt?.PresetId != presetId)
            return response;

        response.JoinCount = attempt.Results.Count;
        response.TotalDamage = attempt.Results.Sum(result => result.Damage);
        response.TotalRushPoint = attempt.Results.Sum(result => result.Points);
        response.JoinData.CsnList.AddRange(RaidRushService.UsedCharacters(attempt));
        response.Teams.AddRange(attempt.Teams.Select(team => team.ToByteString()));
        return response;
    }
}

[GameRequest("/raidrush/raid/get/elementdata")]
public sealed class RaidRushElement : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetRaidRushElementRaidData>();
        var user = GetUser();
        var response = new ResGetRaidRushElementRaidData { PeriodResult = RaidRushPeriodResult.Failure };
        var presets = RaidRushService.Presets.Where(preset => preset.ElementId == request.ElementId).ToArray();
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId) && presets.Length > 0)
        {
            response.PeriodResult = RaidRushPeriodResult.Success;
            lock (user)
            {
                var state = RaidRushService.Find(user);
                foreach (var preset in presets)
                {
                    var best = state?.BossResults.GetValueOrDefault(preset.Id);
                    response.RaidDataList.Add(new NetUserRaidRushRaidData
                    {
                        PresetId = preset.Id,
                        BestDamage = best?.Damage ?? 0,
                        BestRushPoint = best?.Points ?? 0,
                        IsInProgress = state?.Attempt?.PresetId == preset.Id
                    });
                }
            }
            if (response.RaidDataList.MaxBy(raid => raid.BestRushPoint) is { BestRushPoint: > 0 } bestRaid)
                response.BestPresetId = bestRaid.PresetId;
            int selected = RaidRushService.RankingPreset(GuildService.FindMembership(user.ID));
            if (selected > 0)
                response.RankingRaidPresetId = selected;
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/get/singledata")]
public sealed class RaidRushSingle : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushSelectionRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushSingleRaidData { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId) &&
            RaidRushService.Presets.Any(preset => preset.Id == request.SelectionId))
        {
            lock (user)
            {
                response = RaidRushBattle.GetStatus(RaidRushService.Find(user)?.Attempt, request.SelectionId);
                var shownTeams = RaidRushBattle.Teams(user, request.SelectionId)
                    .ToDictionary(team => team.TeamNumber);
                foreach (var team in response.Teams.Select(NetTeamData.Parser.ParseFrom))
                    shownTeams[team.TeamNumber] = team;
                response.Teams.Clear();
                response.Teams.AddRange(shownTeams.Values.OrderBy(team => team.TeamNumber).Select(team => team.ToByteString()));
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/open")]
public sealed class RaidRushOpen : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqOpenRaidRushRaid>();
        var user = GetUser();
        long guildNumber = GuildService.FindMembership(user.ID)?.Number ?? 0;
        var response = new ResGetRaidRushSingleRaidData { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId) &&
            RaidRushService.Presets.Any(preset => preset.Id == request.PresetId))
        {
            lock (user)
            {
                if (RaidRushBattle.TryOpen(user, request.PresetId, request.TeamList, guildNumber) is { } attempt)
                {
                    JsonDb.Save();
                    response = RaidRushBattle.GetStatus(attempt, request.PresetId);
                    var shownTeams = RaidRushBattle.Teams(user, request.PresetId)
                        .ToDictionary(team => team.TeamNumber);
                    foreach (var team in attempt.Teams)
                        shownTeams[team.TeamNumber] = team;
                    response.Teams.Clear();
                    response.Teams.AddRange(shownTeams.Values.OrderBy(team => team.TeamNumber)
                        .Select(team => team.ToByteString()));
                }
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/enter")]
public sealed class RaidRushEnterBattle : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqEnterRaidRushRaid>();
        var user = GetUser();
        long guildNumber = GuildService.FindMembership(user.ID)?.Number ?? 0;
        var response = new ResEnterRaidRushRaid { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId))
        {
            lock (user)
            {
                if (RaidRushBattle.TryEnter(user, request.PresetId, request.Team, guildNumber) is { } attempt)
                {
                    JsonDb.Save();
                    response = new()
                    {
                        TotalDamage = attempt.Results.Sum(result => result.Damage),
                        TotalRushPoint = attempt.Results.Sum(result => result.Points)
                    };
                }
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/set/damage")]
public sealed class RaidRushSetDamage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetRaidRushRaidDamage>();
        var user = GetUser();
        var response = new ResSetRaidRushRaidDamage { PeriodResult = RaidRushPeriodResult.Failure };
        var preset = RaidRushService.Presets.FirstOrDefault(item => item.Id == request.PresetId);
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId) && preset != null &&
            request.BattleData is { Damage: >= 0, RushPoint: >= 0 } battle)
        {
            lock (user)
            {
                response = Submit(user, preset, battle, request.BattleResult, out bool changed);
                if (changed)
                    JsonDb.Save();
            }
        }
        await WriteDataAsync(response);
    }

    internal static ResSetRaidRushRaidDamage Submit(User user, Phantom.Server.Data.RaidRushBattlePresetRecord preset,
        NetRaidRushRaidSingleBattleData battle, int battleResult, out bool changed)
    {
        changed = false;
        var state = RaidRushService.Find(user);
        if (state == null)
            return new() { PeriodResult = RaidRushPeriodResult.Failure };

        var attempt = state.Attempt;
        bool quit = battleResult is 4 or 6;
        if (attempt?.PresetId == preset.Id && attempt.PendingTeam == battle.TeamNumber &&
            !attempt.Results.Any(result => result.TeamNumber == battle.TeamNumber))
        {
            attempt.PendingTeam = null;
            changed = true;
            if (quit)
            {
                attempt.LastQuitTeam = battle.TeamNumber;
                return DamageResponse(RaidRushBattle.GetStatus(attempt, preset.Id));
            }

            var oldMedal = RaidRushService.Trophies(state).FirstOrDefault(medal => medal.ElementId == preset.ElementId);
            int maximumPoints = (RaidRushService.BattleManager?.RushPointValue ?? 0) + preset.RushPointBattleBonus;
            var members = attempt.Teams.Single(team => team.TeamNumber == battle.TeamNumber).Slots
                .Where(slot => slot.ValueType == 0 && slot.Value > 0)
                .Select(slot => (slot, character: user.GetCharacterBySerialNumber(slot.Value)))
                .Where(pair => pair.character != null)
                .Select(pair => new RaidRushTeamMember(pair.slot.Slot, pair.character!.Tid,
                    preset.CharacterLevel, pair.character.CostumeId, pair.character.Csn)).ToList();
            attempt.Results.Add(new RaidRushBattleResult(battle.TeamNumber,
                Math.Min(battle.Damage, preset.RushPointMaxValue), Math.Min(battle.RushPoint, maximumPoints))
            {
                Members = members
            });

            var response = DamageResponse(RaidRushBattle.GetStatus(attempt, preset.Id));
            if (attempt.Results.Count == (attempt.StartedFromEnter ? RaidRushBattle.MaxTeams : attempt.Teams.Count))
            {
                RaidRushService.Finish(state, attempt);
                AddBestRecord(response, state, preset.Id, preset.ElementId);
                var medal = RaidRushService.Trophies(state).FirstOrDefault(item => item.ElementId == preset.ElementId);
                if (medal is { RushPoint: > 0 } &&
                    (oldMedal is not { RushPoint: > 0 } || medal.Rank < oldMedal.Rank))
                    response.FinalTrophyData = new() { IsNewTrophyAcquired = true, TrophyRank = medal.Rank };
            }
            return response;
        }

        // After Quit, some 155 battles send one more result with zero damage before returning to the lobby.
        if (attempt?.PresetId == preset.Id && attempt.PendingTeam == null && attempt.LastQuitTeam == battle.TeamNumber &&
            (quit || (battleResult == 1 && battle.Damage == 0)))
            return DamageResponse(RaidRushBattle.GetStatus(attempt, preset.Id));

        if ((attempt ?? state.LastCompletedAttempt) is { } previous && previous.PresetId == preset.Id &&
            previous.Results.Any(result => result.TeamNumber == battle.TeamNumber))
        {
            var response = DamageResponse(RaidRushBattle.GetStatus(previous, preset.Id));
            AddBestRecord(response, state, preset.Id, preset.ElementId);
            return response;
        }

        return new() { PeriodResult = RaidRushPeriodResult.Failure };
    }

    private static void AddBestRecord(ResSetRaidRushRaidDamage response, RaidRushSeasonState state, int boss, int element)
    {
        if (state.BossResults.GetValueOrDefault(boss) is { } best)
            response.BestRecordData = new()
            {
                BossBestRushPoint = best.Points,
                ElementBestRushPoint = RaidRushService.Elements(state)
                    .FirstOrDefault(record => record.ElementId == element)?.BestRushPoint ?? 0
            };
    }

    private static ResSetRaidRushRaidDamage DamageResponse(ResGetRaidRushSingleRaidData status) => new()
    {
        JoinCount = status.JoinCount,
        TotalDamage = status.TotalDamage,
        TotalRushPoint = status.TotalRushPoint,
        JoinData = status.JoinData
    };
}

[GameRequest("/raidrush/raid/close")]
public sealed class RaidRushClose : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushSelectionRequest>();
        var user = GetUser();
        var response = new ResCloseRaidRushRaid { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId))
        {
            lock (user)
            {
                var state = RaidRushService.Find(user);
                if (state?.Attempt is { } attempt && attempt.PresetId == request.SelectionId)
                {
                    RaidRushService.Finish(state, attempt);
                    JsonDb.Save();
                }
                response.PeriodResult = RaidRushPeriodResult.Success;
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/get/log")]
public sealed class RaidRushLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushSelectionRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushRaidLog();
        if (!RaidRushService.AcceptsBattle(request.RaidRushManagerId))
            response.PeriodResult = RaidRushPeriodResult.Failure;
        else
        {
            lock (user)
            {
                var state = RaidRushService.Find(user);
                var attempt = state?.Attempt?.PresetId == request.SelectionId
                    ? state.Attempt : state?.LastCompletedAttempt;
                if (attempt?.PresetId == request.SelectionId)
                    response.LogList.AddRange(attempt.Results.Select(ToLog));
                else if (state?.LatestResults.GetValueOrDefault(request.SelectionId) is { } results)
                    response.LogList.AddRange(results.Select(ToLog));
            }
        }
        await WriteDataAsync(response);
    }

    internal static NetRaidRushRaidLog ToLog(RaidRushBattleResult result)
    {
        var log = new NetRaidRushRaidLog
        {
            TeamNumber = result.TeamNumber, Damage = result.Damage, RushPoint = result.Points
        };
        log.Team.AddRange(result.Members.Select(member => new NetRaidRushRaidTeamCharacter
        {
            Slot = member.Slot, Tid = member.Tid, Lv = member.Level, CostumeId = member.CostumeId
        }));
        return log;
    }
}

[GameRequest("/raidrush/raid/get/bestlog")]
public sealed class RaidRushBestLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushSelectionRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushRaidLog();
        if (!RaidRushService.AcceptsBattle(request.RaidRushManagerId))
            response.PeriodResult = RaidRushPeriodResult.Failure;
        else
        {
            lock (user)
            {
                if (RaidRushService.Find(user)?.BossResults.GetValueOrDefault(request.SelectionId) is { } best)
                    response.LogList.AddRange(best.Results.Select(RaidRushLog.ToLog));
            }
        }
        await WriteDataAsync(response);
    }
}
