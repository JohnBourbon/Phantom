using Google.Protobuf;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Guild;
using Phantom.Server.Protos.RaidRush;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/raidrush/unionranking/get/bestuniondata")]
public sealed class RaidRushBestUnions : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushBestUnionData { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId))
        {
            response.PeriodResult = RaidRushPeriodResult.Success;
            var guild = GuildService.FindMembership(user.ID);
            response.Result = guild == null ? RaidRushUnionResult.NotJoinedUnion : RaidRushUnionResult.UnionSuccess;
            if (RaidRushService.RankingPreset(guild) is > 0 and var selected)
                response.RankingRaidPresetId = selected;
            var scores = RaidRushService.UnionScores();
            foreach (var preset in RaidRushService.Presets)
            {
                var standings = RaidRushService.Standings(scores, preset.Id);
                if (standings.FirstOrDefault() is { Guild: { } leader, Points: var points })
                    response.BestUnionList.Add(new NetRaidRushBestUnionData
                    {
                        PresetId = preset.Id,
                        BestUnion = RaidRushService.RankingRow(leader, points > 0 ? 1 : 0, points,
                            standings.Count(row => row.Points > 0))
                    });
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/unionranking/get/detaildata")]
public sealed class RaidRushUnionRanking : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushSelectionRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushDetailUnionRanking { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId) &&
            (request.SelectionId == 0 || RaidRushService.Presets.Any(preset => preset.Id == request.SelectionId)))
        {
            response.PeriodResult = RaidRushPeriodResult.Success;
            var guild = GuildService.FindMembership(user.ID);
            response.Result = guild == null ? RaidRushUnionResult.NotJoinedUnion : RaidRushUnionResult.UnionSuccess;
            var scores = RaidRushService.UnionScores();
            var bossRanking = GetRanking(scores, request.SelectionId > 0 ? request.SelectionId : null);
            var overall = request.SelectionId > 0 ? GetRanking(scores, null) : bossRanking;
            response.RankingList.AddRange(bossRanking.Take(100));
            response.AllUnionRankingList.AddRange(overall.Take(100));
            response.TotalUnionCount = bossRanking.Length;
            response.TotalAllUnionCount = overall.Length;
            if (guild != null)
            {
                response.MyUnionRankingData = FindRow(bossRanking, guild.Number);
                response.MyAllUnionRankingData = FindRow(overall, guild.Number);
            }
        }
        await WriteDataAsync(response);
    }

    private static NetRaidRushUnionRankingData? FindRow(IEnumerable<NetRaidRushUnionRankingData> rows, long guildNumber) =>
        rows.FirstOrDefault(row => NetSimpleGuildData.Parser.ParseFrom(row.GuildData).Gsn == guildNumber);

    private static NetRaidRushUnionRankingData[] GetRanking(
        (Phantom.Server.Models.GuildDetails Guild, Dictionary<int, int> Scores)[] scores, int? presetId)
    {
        var standings = RaidRushService.Standings(scores, presetId);
        int participants = standings.Count(row => row.Points > 0);
        return standings.Select((row, index) => RaidRushService.RankingRow(row.Guild,
            row.Points > 0 ? index + 1 : 0, row.Points, participants)).ToArray();
    }
}

[GameRequest("/raidrush/unionranking/get/rankingraidtotaldata")]
public sealed class RaidRushUnionRankingOverview : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushUnionRankingRaidTotalData { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId))
        {
            response.PeriodResult = RaidRushPeriodResult.Success;
            var guild = GuildService.FindMembership(user.ID);
            response.CurrentGuildInfo = RaidRushService.CurrentGuild(user, guild);
            if (guild == null)
                response.Result = RaidRushUnionResult.NotJoinedUnion;
            else
            {
                if (RaidRushService.RankingPreset(guild) is > 0 and var selected)
                    response.RankingRaidPresetId = selected;
                var scores = RaidRushService.UnionScores();
                foreach (var preset in RaidRushService.Presets)
                {
                    var standings = RaidRushService.Standings(scores, preset.Id);
                    int index = Array.FindIndex(standings, row => row.Guild.Number == guild.Number);
                    response.TotalDataList.Add(new NetRaidRushUnionRankingRaidTotalData
                    {
                        PresetId = preset.Id,
                        TotalRushPoint = index >= 0 ? standings[index].Points : 0,
                        TotalUnionCount = standings.Length,
                        Ranking = index >= 0 && standings[index].Points > 0 ? index + 1 : 0
                    });
                }
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/unionranking/set/unionrankingraid")]
public sealed class RaidRushSelectUnionBoss : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetRaidRushUnionRankingRaid>();
        var user = GetUser();
        var guild = GuildService.FindMembership(user.ID);
        var response = new ResSetRaidRushUnionRankingRaid { CurrentGuildInfo = RaidRushService.CurrentGuild(user, guild) };
        if (!RaidRushService.AcceptsBattle(request.RaidRushManagerId))
            response.PeriodResult = RaidRushPeriodResult.Failure;
        else if (guild == null || !response.CurrentGuildInfo.IsMasterOrManager ||
            !RaidRushService.Presets.Any(preset => preset.Id == request.TargetPresetId))
            response.RankingRaidResult = 1;
        else
        {
            JsonDb.Instance.RaidRushRankingPresets.GetOrAdd(RaidRushNavigation.EventId, _ => new())[guild.Number] =
                request.TargetPresetId;
            response.CurrentRankingRaidPresetId = request.TargetPresetId;
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/get/uniontotaldata")]
public sealed class RaidRushUnionPoints : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushRaidUnionTotalData { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId))
        {
            response.PeriodResult = RaidRushPeriodResult.Success;
            var guild = GuildService.FindMembership(user.ID);
            if (guild != null)
            {
                if (RaidRushService.RankingPreset(guild) is > 0 and var selected)
                    response.RankingRaidPresetId = selected;
                var scores = RaidRushService.UnionScores().FirstOrDefault(row => row.Guild.Number == guild.Number).Scores;
                foreach (var preset in RaidRushService.Presets)
                {
                    response.UnionDataList.Add(new NetUserRaidRushRaidUnionData
                    {
                        PresetId = preset.Id, RushPoint = scores?.GetValueOrDefault(preset.Id) ?? 0
                    });
                }
            }
        }
        await WriteDataAsync(response);
    }
}
