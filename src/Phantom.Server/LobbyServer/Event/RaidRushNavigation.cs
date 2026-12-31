using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.LobbyServer.Guild;
using Phantom.Server.Models;
using Phantom.Server.Protos.RaidRush;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Event;

internal static class RaidRushNavigation
{
    private const int EventId = 250001;
    private const int ManagerId = 1;
    private const int EventType = 68;

    // These values exist in the 155 client but are absent from the older generated enum.
    internal const NetFeatureKind Feature = (NetFeatureKind)1038;
    internal const NetFeatureKind BattleFeature = (NetFeatureKind)1039;

    // The first season closes at 05:00 UTC+9 on January 28.
    private static readonly DateTime Start = new(2026, 12, 31, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = new(2027, 1, 27, 20, 0, 0, DateTimeKind.Utc);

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
        _ = GetUser();
        var response = new RaidRushRedDotResponse();
        if (RaidRushNavigation.Accepts(req.RaidRushManagerId))
            response.PeriodData = RaidRushNavigation.Period();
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

        var response = new RaidRushEntryResponse
        {
            MissionData = new(),
            CurrentGuildInfo = new()
        };
        if (GuildService.FindMembership(user.ID) is { } guild)
        {
            response.MyGuildData = GuildResponse.CreateSummary(guild).ToByteString();
            response.CurrentGuildInfo.CurrentGsn = guild.Number;
            response.CurrentGuildInfo.IsMasterOrManager = guild.Members.Any(member =>
                member.UserId == user.ID && member.Role is GuildRole.Leader or GuildRole.Officer);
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
        _ = GetUser();
        await WriteDataAsync(RaidRushNavigation.Accepts(req.RaidRushManagerId)
            ? new RaidRushOverviewResponse { MissionData = new() }
            : new RaidRushOverviewResponse { PeriodResult = RaidRushPeriodResult.Failure });
    }
}
