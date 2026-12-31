using Google.Protobuf;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Protos.RaidRush;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Event;

internal static class RaidRushBattle
{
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
                if (response.Teams.Count == 0 && user.UserTeams.TryGetValue(RaidRushNavigation.TeamType, out var teams))
                    response.Teams.AddRange(teams.Teams.Select(team => team.ToByteString()));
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
                var existing = RaidRushService.Find(user)?.Attempt;
                if (existing?.PresetId == request.PresetId)
                    response = RaidRushBattle.GetStatus(existing, request.PresetId);
                else if (existing == null && request.TeamList.Count is > 0 and <= 5 &&
                    request.TeamList.Distinct().Count() == request.TeamList.Count &&
                    user.UserTeams.TryGetValue(RaidRushNavigation.TeamType, out var teams))
                {
                    var attempt = new RaidRushAttempt
                    {
                        PresetId = request.PresetId,
                        GuildNumber = guildNumber,
                        Teams = teams.Teams.Where(team => request.TeamList.Contains(team.TeamNumber))
                            .OrderBy(team => request.TeamList.IndexOf(team.TeamNumber)).Select(team => team.Clone()).ToList()
                    };
                    var members = attempt.Teams.SelectMany(RaidRushService.Characters).ToArray();
                    if (attempt.Teams.Count == request.TeamList.Count &&
                        attempt.Teams.All(team => RaidRushService.CanRunTeam(user, team, attempt)) &&
                        members.Distinct().Count() == members.Length)
                    {
                        RaidRushService.GetState(user).Attempt = attempt;
                        JsonDb.Save();
                        response = RaidRushBattle.GetStatus(attempt, request.PresetId);
                    }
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
        var response = new ResEnterRaidRushRaid { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId))
        {
            lock (user)
            {
                var attempt = RaidRushService.Find(user)?.Attempt;
                if (attempt?.PresetId == request.PresetId &&
                    (attempt.PendingTeam == null || attempt.PendingTeam == request.Team) &&
                    !attempt.Results.Any(result => result.TeamNumber == request.Team) &&
                    attempt.Teams.FirstOrDefault(team => team.TeamNumber == request.Team) is { } team &&
                    RaidRushService.CanRunTeam(user, team, attempt))
                {
                    attempt.PendingTeam = request.Team;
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
                var state = RaidRushService.Find(user);
                var attempt = state?.Attempt;
                if (state != null && attempt?.PresetId == request.PresetId && attempt.PendingTeam == battle.TeamNumber &&
                    !attempt.Results.Any(result => result.TeamNumber == battle.TeamNumber))
                {
                    var oldMedal = RaidRushService.Trophies(state).FirstOrDefault(medal => medal.ElementId == preset.ElementId);
                    attempt.PendingTeam = null;
                    if (request.BattleResult is not (4 or 6))
                    {
                        int maximumPoints = (RaidRushService.BattleManager?.RushPointValue ?? 0) + preset.RushPointBattleBonus;
                        attempt.Results.Add(new RaidRushBattleResult(battle.TeamNumber,
                            Math.Min(battle.Damage, preset.RushPointMaxValue), Math.Min(battle.RushPoint, maximumPoints)));
                    }

                    var status = RaidRushBattle.GetStatus(attempt, request.PresetId);
                    response = DamageResponse(status);
                    if (attempt.Results.Count == attempt.Teams.Count)
                    {
                        RaidRushService.Finish(state, attempt);
                        var medal = RaidRushService.Trophies(state).FirstOrDefault(item => item.ElementId == preset.ElementId);
                        response.BestRecordData = new()
                        {
                            BossBestRushPoint = state.BossResults[request.PresetId].Points,
                            ElementBestRushPoint = medal?.RushPoint ?? 0
                        };
                        if (medal is { RushPoint: > 0 } &&
                            (oldMedal is not { RushPoint: > 0 } || medal.Rank < oldMedal.Rank))
                            response.FinalTrophyData = new() { IsNewTrophyAcquired = true, TrophyRank = medal.Rank };
                    }
                    JsonDb.Save();
                }
                else if ((attempt ?? state?.LastCompletedAttempt) is { } previous &&
                    previous.PresetId == request.PresetId &&
                    previous.Results.Any(result => result.TeamNumber == battle.TeamNumber))
                {
                    response = DamageResponse(RaidRushBattle.GetStatus(previous, request.PresetId));
                    if (state?.BossResults.GetValueOrDefault(request.PresetId) is { } best)
                        response.BestRecordData = new()
                        {
                            BossBestRushPoint = best.Points,
                            ElementBestRushPoint = RaidRushService.Elements(state)
                                .FirstOrDefault(element => element.ElementId == preset.ElementId)?.BestRushPoint ?? 0
                        };
                }
            }
        }
        await WriteDataAsync(response);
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
            }
        }
        await WriteDataAsync(response);
    }

    internal static NetRaidRushRaidLog ToLog(RaidRushBattleResult result) => new()
    {
        TeamNumber = result.TeamNumber, Damage = result.Damage, RushPoint = result.Points
    };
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
