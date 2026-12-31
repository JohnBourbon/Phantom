using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.LobbyServer.Guild;
using Phantom.Server.Models;
using Phantom.Server.Protos.RaidRush;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Event;

internal static class RaidRushNavigation
{
    internal const int EventId = 250001;
    internal const int LoginEventId = 250002;
    internal const int ManagerId = 1;
    internal const int TeamType = 32;
    private const int EventType = 68;

    // These values exist in the 155 client but are absent from the older generated enum.
    internal const NetFeatureKind Feature = (NetFeatureKind)1038;
    internal const NetFeatureKind BattleFeature = (NetFeatureKind)1039;

    // The first season closes at 05:00 UTC+9 on January 28.
    private static readonly DateTime Start = new(2026, 12, 31, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = new(2027, 1, 27, 20, 0, 0, DateTimeKind.Utc);
    internal static readonly DateTime LoginEnd = new(2027, 1, 20, 20, 0, 0, DateTimeKind.Utc);

    internal static bool LoginIsOpen(DateTime now) => now < LoginEnd && IsOpen(now);

    internal static bool IsOpen(DateTime now) =>
        now >= Start && now < End &&
        GameData.Instance.eventManagers.TryGetValue(EventId, out var record) &&
        (int)record.EventSystemType == EventType;

    internal static bool Accepts(int managerId) =>
        (managerId is 0 or ManagerId) && IsOpen(DateTime.UtcNow);

    internal static NetEventData? EventData() =>
        IsOpen(DateTime.UtcNow) ? new()
        {
            Id = EventId,
            EventSystemType = EventType,
            EventStartDate = Start.Ticks,
            EventVisibleDate = Start.Ticks,
            EventEndDate = End.Ticks,
            EventDisableDate = End.Ticks
        } : null;

    internal static RaidRushPeriod Period() => new()
    {
        VisibleDate = Start.Ticks,
        StartDate = Start.Ticks,
        UnionRankFixDate = End.Ticks,
        EndDate = End.Ticks,
        RankCalculateDate = End.Ticks,
        DisableDate = End.Ticks
    };
}

[GameRequest("/raidrush/get/reddotdata")]
public sealed class RaidRushRedDot : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        var response = new RaidRushRedDotResponse();
        if (RaidRushNavigation.Accepts(req.RaidRushManagerId))
        {
            response.PeriodData = RaidRushNavigation.Period();
            lock (user)
                response.IsAchievementMissionRewardAvailable =
                    RaidRushService.AvailableRewards(RaidRushService.Mission(RaidRushService.Find(user))).Length > 0;
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/get/enterdata")]
public sealed class RaidRushEntry : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        if (!RaidRushNavigation.Accepts(req.RaidRushManagerId))
        {
            await WriteDataAsync(new RaidRushEntryResponse { PeriodResult = RaidRushPeriodResult.Failure });
            return;
        }

        var guild = GuildService.FindMembership(user.ID);
        var standings = RaidRushService.Standings(RaidRushService.UnionScores());
        var ranking = Array.FindIndex(standings, row => row.Guild.Number == guild?.Number && row.Points > 0);
        var response = new RaidRushEntryResponse
        {
            CurrentGuildInfo = RaidRushService.CurrentGuild(user, guild),
            TotalUnionCount = standings.Length
        };
        lock (user)
        {
            var state = RaidRushService.Find(user);
            response.MissionData = RaidRushService.Mission(state);
            response.IsNewTrophyPresent = RaidRushService.Trophies(state).Any(trophy => trophy.IsNewInProfile);
        }
        response.TopGuildDataList.AddRange(standings.Take(3)
            .Select(row => GuildResponse.CreateSummary(row.Guild).ToByteString()));
        if (guild != null)
        {
            if (ranking >= 0)
                response.Ranking = ranking + 1;
            if (RaidRushService.RankingPreset(guild) is > 0 and var selected)
                response.RankingRaidPresetId = selected;
            response.MyGuildData = GuildResponse.CreateSummary(guild).ToByteString();
        }
        else
        {
            response.Result = RaidRushUnionResult.NotJoinedUnion;
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/get/totaldata")]
public sealed class RaidRushOverview : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        var response = new RaidRushOverviewResponse { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(req.RaidRushManagerId))
        {
            response.PeriodResult = RaidRushPeriodResult.Success;
            lock (user)
            {
                var state = RaidRushService.Find(user);
                response.ElementDataList.AddRange(RaidRushService.Elements(state));
                response.MissionData = RaidRushService.Mission(state);
                response.IsRushPointGuideConfirmed = state?.PointGuideConfirmed == true;
            }
            var selected = RaidRushService.RankingPreset(GuildService.FindMembership(user.ID));
            if (selected > 0)
                response.RankingRaidPresetId = selected;
        }
        await WriteDataAsync(response);
    }
}
