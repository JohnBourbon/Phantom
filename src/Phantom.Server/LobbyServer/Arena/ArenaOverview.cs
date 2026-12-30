using Google.Protobuf.WellKnownTypes;

namespace Phantom.Server.LobbyServer.Arena;

internal static class ArenaOverview
{
    // Entry payloads follow EpinelPS (muaddib1201/EpinelPS, nikke/integration).
    internal const int ServerId = 1001;
    private static readonly TimeSpan SeasonLength = TimeSpan.FromDays(14);

    internal static NetArenaData Player(User user) =>
        new() { User = LobbyHandler.CreateWholeUserDataFromDbUser(user) };

    internal static NetSchedule RookieSeason(DateTime now)
    {
        var start = SeasonStart(now);
        return Window(start, start + SeasonLength);
    }

    internal static NetSchedule SpecialSeason(DateTime now) => new()
    {
        Periodic = new NetPeriodicSchedule
        {
            InitialStartTime = SeasonStart(now).Ticks,
            Duration = SeasonLength.Ticks,
            Period = SeasonLength.Ticks
        }
    };

    internal static NetChampionArenaBadgeData Champion(DateTime now)
    {
        var start = SeasonStart(now);
        var end = start + SeasonLength;
        return new()
        {
            ChampionArenaContentsState = ChampionArenaContentsState.Success,
            CurrentOrLastSeasonStartAt = Timestamp.FromDateTime(start),
            Schedule = new()
            {
                ScheduleType = ChampionArenaScheduleType.LeagueWait,
                Schedules = { Window(start, end) }
            },
            NextSchedule = new()
            {
                ScheduleType = ChampionArenaScheduleType.LeagueWait,
                Schedules = { Window(end, end + SeasonLength) }
            }
        };
    }

    private static NetSchedule Window(DateTime start, DateTime end) =>
        new() { OnlyOnce = new NetOnlyOnceSchedule { StartAt = start.Ticks, EndAt = end.Ticks } };

    private static DateTime SeasonStart(DateTime now) =>
        now.AddTicks(-((now - DateTime.UnixEpoch).Ticks % SeasonLength.Ticks));
}
