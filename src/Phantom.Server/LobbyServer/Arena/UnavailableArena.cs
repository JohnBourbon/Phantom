using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Arena;

internal static class UnavailableArena
{
    // The client uses plays already made to calculate the free-attempt badge.
    internal static int RookiePlayCount => GetFreePlayLimit(ArenaType.ArenaNormal, 5);
    internal static int SpecialPlayCount => GetFreePlayLimit(ArenaType.ArenaSpecial, 2);

    private static int GetFreePlayLimit(ArenaType type, int fallback) =>
        GameData.Instance.ArenaTable.Values.FirstOrDefault(arena => arena.ArenaType == type)?.FreePlayCount ?? fallback;

    internal static NetChampionArenaBadgeData ChampionBadge() => new()
    {
        Schedule = new(),
        NextSchedule = new(),
        CurrentOrLastSeasonStartAt = new(),
        ChampionArenaContentsState = ChampionArenaContentsState.SeasonClosed
    };
}
