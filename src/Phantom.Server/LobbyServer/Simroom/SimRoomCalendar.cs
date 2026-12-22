using Phantom.Server.Data;
using Google.Protobuf.WellKnownTypes;

namespace Phantom.Server.LobbyServer.Simroom;

internal static class SimRoomCalendar
{
    private const int WeeksPerRewardPeriod = 2;
    private const int DaysPerRewardPeriod = 7 * WeeksPerRewardPeriod;
    private static readonly DateTime FirstRewardMonday = DateTime.UnixEpoch.AddDays(4);

    public static NetSimRoomOverclockSeasonData GetActive(IConfiguration configuration, DateTimeOffset now)
    {
        foreach (var window in configuration.GetSection("SimulationRoom:OverclockSeasons").GetChildren())
        {
            if (!int.TryParse(window["Season"], out int season) ||
                !GameData.Instance.SimulationRoomOcSeasonTable.ContainsKey(season) ||
                !DateTimeOffset.TryParse(window["StartsAt"], System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var start) ||
                !DateTimeOffset.TryParse(window["EndsAt"], System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var end) ||
                now < start || now >= end)
                continue;

            int subSeason = 1 + (GetRewardPeriodStart(now) - GetRewardPeriodStart(start)).Days / DaysPerRewardPeriod;
            return new NetSimRoomOverclockSeasonData
            {
                Season = season,
                SubSeason = subSeason,
                SeasonWeekCount = (int)Math.Ceiling((end - start).TotalDays / 7d),
                SeasonStartDate = Timestamp.FromDateTimeOffset(start),
                SeasonEndDate = Timestamp.FromDateTimeOffset(end),
                IsSeasonOpen = true
            };
        }
        // Keep local servers playable between configured seasons. Reuse the same
        // season and sub-season IDs across display windows to preserve records.
        var data = GameData.Instance;
        var newestPlayableSeason = data.SimulationRoomBattleEventTable.Values
            .Where(battle => battle.UseOcMode && data.SimulationRoomOcSeasonTable.ContainsKey(battle.UseSeasonId))
            .GroupBy(battle => (battle.UseSeasonId, battle.BattleEventGroup))
            .Where(group => group.Any(battle => battle.EventType == SimulationRoomEvent.BossBattle) &&
                group.Any(battle => battle.EventType is SimulationRoomEvent.NormalBattle or SimulationRoomEvent.EliteBattle))
            .Select(group => group.Key.UseSeasonId)
            .DefaultIfEmpty()
            .Max();

        if (newestPlayableSeason > 0)
        {
            var windowStart = GetRewardPeriodStart(now);
            return new NetSimRoomOverclockSeasonData
            {
                Season = newestPlayableSeason,
                SubSeason = 1,
                SeasonWeekCount = WeeksPerRewardPeriod,
                SeasonStartDate = Timestamp.FromDateTimeOffset(windowStart),
                SeasonEndDate = Timestamp.FromDateTimeOffset(windowStart.AddDays(DaysPerRewardPeriod)),
                IsSeasonOpen = true
            };
        }

        // The lobby reads these dates even when no playable game data is loaded.
        return new NetSimRoomOverclockSeasonData
        {
            IsSeasonOpen = false,
            SeasonStartDate = Timestamp.FromDateTime(DateTime.UnixEpoch),
            SeasonEndDate = Timestamp.FromDateTime(DateTime.UnixEpoch)
        };
    }

    public static DateTimeOffset GetRewardPeriodStart(DateTimeOffset now)
    {
        var weekStart = User.GetWeeklyMissionResetTime(now.UtcDateTime);
        int weeksSinceAnchor = (weekStart.Date - FirstRewardMonday).Days / 7;
        return weekStart.AddDays(weeksSinceAnchor % WeeksPerRewardPeriod == 0 ? 0 : -7);
    }

    public static bool OptionsMatch(int season, IEnumerable<int> optionIds)
    {
        var data = GameData.Instance;
        var seasonRecord = data.SimulationRoomOcSeasonTable[season];
        var groupIds = data.SimulationRoomOcOptionGroupTable.Values
            .Where(group => group.SeasonGroup == seasonRecord.OptionGroupId || group.Id == seasonRecord.OptionGroupId)
            .Select(group => group.Id).ToHashSet();
        var used = new HashSet<int>();
        return optionIds.All(id => used.Add(id) && data.SimulationRoomOcOptionTable.TryGetValue(id, out var option) &&
            groupIds.Contains(option.GroupId));
    }
}
