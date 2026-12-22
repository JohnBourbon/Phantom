namespace Phantom.Server.Models;

public sealed class DailySupportUsage
{
    public int DayNumber { get; init; }
    public Dictionary<int, Dictionary<int, int>> UsedByTeamType { get; init; } = [];
    public HashSet<SupportBattleEntry> ChargedEntries { get; init; } = [];
}

public sealed record SupportBattleEntry(int TeamType, int StageId, int TeamNumber, long ClientTime);
