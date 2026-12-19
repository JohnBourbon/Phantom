namespace Phantom.Server.Models;

public sealed class MpdEventState
{
    public int DailyDay { get; set; } = -1;
    public int DailyRewardProgress { get; set; }
    public bool IsDailyRewarded { get; set; }
    public int UpgradeCoin { get; set; }
    public int SpentUpgradeCoin { get; set; }
    public int HighScore { get; set; }
    public int LastPlayedCharacterId { get; set; }
    public long TotalPlays { get; set; }
    public long TotalCoins { get; set; }
    public long TotalFuel { get; set; }
    public long TotalScore { get; set; }
    public Dictionary<int, long> CharacterPlays { get; set; } = [];
    public Dictionary<int, int> SkillLevels { get; set; } = [];
    public HashSet<int> ClaimedMissions { get; set; } = [];
    public Dictionary<int, bool> Cutscenes { get; set; } = [];


    public Dictionary<string, string> FinishPacketReceipts { get; set; } = [];

    internal MpdEventState Copy() => new()
    {
        DailyDay = DailyDay,
        DailyRewardProgress = DailyRewardProgress,
        IsDailyRewarded = IsDailyRewarded,
        UpgradeCoin = UpgradeCoin,
        SpentUpgradeCoin = SpentUpgradeCoin,
        HighScore = HighScore,
        LastPlayedCharacterId = LastPlayedCharacterId,
        TotalPlays = TotalPlays,
        TotalCoins = TotalCoins,
        TotalFuel = TotalFuel,
        TotalScore = TotalScore,
        CharacterPlays = new(CharacterPlays),
        SkillLevels = new(SkillLevels),
        ClaimedMissions = new(ClaimedMissions),
        Cutscenes = new(Cutscenes),
        FinishPacketReceipts = new(FinishPacketReceipts)
    };
}
