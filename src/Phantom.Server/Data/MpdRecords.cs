using MemoryPack;

namespace Phantom.Server.Data;

public enum MPDMissionType
{
    GamePlayCount = 0,
    MPRPlayCount = 1,
    MDRPlayCount = 2,
    MMRPlayCount = 3,
    GetCoinCount = 4,
    GetFuelCount = 5,
    PointCount = 6
}

public enum MPDSkillType
{
    IceTurnDecrease = 0,
    SnowSpeedSet = 1,
    SnowStormVisionIncrease = 2,
    BonusPoint = 3,
    FuelUpgrade = 4,
    ExtraLife = 5
}

public enum MPDCutsceneConditionType { None = 0, MPRPlay = 1, MDRPlay = 2, MMRPlay = 3 }
public enum MPDCharacterType { MDR = 0, MMR = 1, MPR = 2 }
public enum MPDItemType { Coin = 0, Fuel = 1, FeverItem = 2, UpgradeCoin = 3 }

[MemoryPackable]
public partial class EventMPDManagerRecord
{
    public int Id;
    public int EventId;
    public int DailyRewardId;
    public int DailyRewardPoint;
    public int TutorialId;
    public string? OpenScenarioId;
    public int CriteriaTimeSet;
    public int CriteriaPointSet;
}

[MemoryPackable]
public partial class EventMPDConfigRecord
{
    public string Id = "";
    public double Value;
}

[MemoryPackable]
public partial class EventMPDMissionRecord
{
    public int Id;
    public MPDMissionType MissionType;
    public int ConditionValue;
    public int ConditionTime;
    public string? NameLocalkey;
    public int MissionOrder;
    public int RewardId;
    public int MpdItemRewardId;
    public int MpdItemRewardValue;
}

[MemoryPackable]
public partial class EventMPDSkillRecord
{
    public int Id;
    public MPDSkillType SkillType;
    public int SkillValue;
    public int SkillLevel;
    public int ConditionItem;
    public int ConditionItemValue;
    public string? NameLocalkey;
    public string? DescriptionLocalkey;
    public string? NextLevelDescriptionLocalkey;
    public string? IconResourceId;
    public int UnlockConditionDate;
    public int SkillOrderGroup;
}

[MemoryPackable]
public partial class EventMPDCutsceneRecord
{
    public int Id;
    public MPDCutsceneConditionType ConditionType;
    public string? NameLocalkey;
    public string? DescriptionLocalkey;
    public string? ResourceId;
    public int Order;
}

[MemoryPackable]
public partial class EventMPDItemRecord
{
    public int Id;
    public MPDItemType ItemType;
    public string? ResourceId;
    public string? NameLocalkey;
    public string? DescriptionLocalkey;
    public double CollisionDiameter;
    public int AdditionalPoint;
    public double AdditionalFuelPoint;
}

[MemoryPackable]
public partial class EventMPDCharacterRecord
{
    public int Id;
    public MPDCharacterType CharacterType;
    public string? ResourceId;
    public string? AnimResourceId;
    public string? NameLocalkey;
    public string? DescriptionLocalkey;
    public int CharacterOrder;
    public int OpenConditionTime;
    public double DefaultFuel;
    public double DefaultSpeed;
    public double SpeedIncrease;
    public double MinSpeed;
    public double MaxSpeed;
    public double DefaultTurnTime;
    public double TurnTimeIncrease;
    public double MinTurnTime;
    public double MaxTurnTime;
    public double IceTurnTimeIncrease;
    public double IceMaxTurnTime;
    public double SnowSpeedDecrease;
    public double SnowTurnTimeDecrease;
    public int SnowStormVisionDiameter;
    public double FuelCountPerSecond;
    public double ItemMagnetSize;
    public int PlusPoint;
    public double MagnetDeductFuel;
}
