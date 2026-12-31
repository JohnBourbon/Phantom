using MemoryPack;

namespace Phantom.Server.Data;

// Fields are kept in their MemoryPack table order.
[MemoryPackable]
public partial class RaidRushManagerRecord
{
    public int Id;
    public string? Name;
    public string? Subtitle;
    public int EventId;
    public string? UiPrefab;
    public string? MainPrefab;
    public string? RankingPrefab;
    public string? RewardsPrefab;
    public int BattleManagerId;
    public int TrophyManagerId;
    public List<int>? Elements;
}

[MemoryPackable]
public partial class RaidRushBattleManagerRecord
{
    public int Id;
    public int MonsterPreset;
    public int RankPreset;
    public int AchievementPreset;
    public int RushPointValue;
    public string? RankMail;
    public string? RankPercentMail;
    public string? RushPointResourceId;
    public string? RushPointName;
    public string? RushPointDescription;
}

[MemoryPackable]
public partial class RaidRushBattlePresetRecord
{
    public int Id;
    public int PresetGroupId;
    public int SoloRaidManagerId;
    public int ElementId;
    public int CharacterLevel;
    public int Wave;
    public int MonsterStageLevel;
    public int MonsterStageLevelChangeGroup;
    public int DynamicObjectStageLevel;
    public int CoverStageLevel;
    public bool SpotAutoControl;
    public long MonsterId;
    public string? WaveName;
    public string? WaveDescription;
    public string? MonsterImageSi;
    public string? MonsterImage;
    public string? MonsterImageMi;
    public long RushPointMaxValue;
    public int RushPointBattleBonus;
}

[MemoryPackable]
public partial class RaidRushAchievementRecord
{
    public int Id;
    public int PresetGroupId;
    public int Step;
    public int ConditionRushPoint;
    public int RewardId;
    public bool IsHighlight;
}

[MemoryPackable]
public partial class RaidRushTrophyManagerRecord
{
    public int Id;
    public int TargetEventId;
    public int TrophyGroupId;
    public string? Name;
    public string? ExhibitionPrefab;
    public string? ProfilePrefab;
}

[MemoryPackable]
public partial class RaidRushTrophyRecord
{
    public int Id;
    public int TrophyGroupId;
    public int ElementId;
    public int Rank;
    public string? ResourceId;
    public string? IconResourceId;
    public string? Name;
    public string? Description;
    public int ConditionRushPoint;
}

[MemoryPackable]
public partial class RaidRushUnionRankRecord
{
    public int Id;
    public int PresetGroupId;
    public int Priority;
    public string? ResourceId;
    public int GrantType;
    public int MinRank;
    public int MaxRank;
    public int RewardId;
    public int EmblemId;
    public string? EmblemName;
    public string? EmblemDescription;
}
