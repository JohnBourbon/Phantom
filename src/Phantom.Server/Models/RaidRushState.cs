namespace Phantom.Server.Models;

public sealed class RaidRushSeasonState
{
    public Dictionary<int, RaidRushBossResult> BossResults { get; set; } = [];
    public Dictionary<int, int> ConfirmedMedalRanks { get; set; } = [];
    public bool PointGuideConfirmed { get; set; }
    public int ClaimedRewardStep { get; set; }
    public RaidRushAttempt? Attempt { get; set; }
    public RaidRushAttempt? LastCompletedAttempt { get; set; }
    public Dictionary<int, List<NetTeamData>> BossTeams { get; set; } = [];
    public Dictionary<int, List<RaidRushBattleResult>> LatestResults { get; set; } = [];
}

public sealed class RaidRushAttempt
{
    public int PresetId { get; set; }
    public long GuildNumber { get; set; }
    public bool StartedFromEnter { get; set; }
    public List<NetTeamData> Teams { get; set; } = [];
    public int? PendingTeam { get; set; }
    public int? LastQuitTeam { get; set; }
    public List<RaidRushBattleResult> Results { get; set; } = [];
}

public sealed record RaidRushBattleResult(int TeamNumber, long Damage, int Points)
{
    public List<RaidRushTeamMember> Members { get; init; } = [];
}

public sealed record RaidRushTeamMember(int Slot, int Tid, int Level, int CostumeId, long Csn = 0);

public sealed record RaidRushBossResult(long Damage, int Points, List<RaidRushBattleResult> Results, long GuildNumber);
