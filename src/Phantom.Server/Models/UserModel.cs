using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.Models;

public class ClearedTutorialData
{
    public int Id { get; set; }
    public int VersionGroup;
}
public class User
{
    private const int BaseDailyCounselCount = 3;
    public Dictionary<int, LycorisState> LycorisEvents { get; set; } = [];
    public Dictionary<int, MpdEventState> MpdEvents { get; set; } = [];

    // User info
    [Obsolete]
    public string? Username { get; set; }
    [Obsolete]
    public string? Password { get; set; }
    [Obsolete]
    public string? PlayerName { get; set; }
    public ulong ID { get; set; }
    [Obsolete]
    public long RegisterTime { get; set; }
    public int LastNormalStageCleared { get; set; }
    public int LastStoryStageCleared { get; set; }
    public int LastHardStageCleared { get; set; }
    public int LastClearedDifficulty { get; set; }
    [Obsolete]
    public string? Nickname { get; set; }
    public int BirthdayMonth { get; set; }
    public int BirthdayDay { get; set; }
    public string Description { get; set; } = "";
    public int ProfileIconId { get; set; } = 30100;
    public bool ProfileIconIsPrism { get; set; } = false;
    public const int DefaultProfileFrameId = 1;
    public int ProfileFrame { get; set; } = DefaultProfileFrameId;
    [Obsolete]
    public bool IsAdmin { get; set; } = false;
    public bool sickpulls { get; set; } = false;
    public bool OrdinaryRecruitEnabled { get; set; }
    public OrdinaryRecruitConfig? OrdinaryRecruit { get; set; }
    public Dictionary<string, OrdinaryRecruitConfig> OrdinaryRecruitPresets { get; set; } = [];
    public bool UnlimitedAdvise { get; set; }
    public bool FixedSocialPointsOnBatchReceive { get; set; }
    public bool CompleteOutpostConstructionOnLoad { get; set; }
    public bool CompleteLoginStampAttendance { get; set; }
    public bool IsBanned { get; set; } = false;
    public int TitleId { get; set; } = 1;
    public DateTime BanStart { get; set; }
    public DateTime BanEnd { get; set; }
    public int BanId { get; set; } = 0;
    public DateTime LastReset { get; set; } = DateTime.MinValue;
    public DateTime? ArenaOverviewEnteredUtc { get; set; }
    public DateOnly LastArenaVoucherGrantDay { get; set; }
    public DateOnly ArenaVoucherSeasonStartDay { get; set; }
    public DailySupportUsage SupportUsage { get; set; } = new();
    public DateTime LastWeeklyReset { get; set; } = DateTime.MinValue;
    public int TriggerHistoryVersion { get; set; }

    // Game data
    public List<string> CompletedScenarios { get; set; } = [];
    public Dictionary<string, FieldInfo> FieldInfo { get; set; } = []; // here for backwards compatibility

    public Dictionary<string, FieldInfoNew> FieldInfoNew { get; set; } = [];
    public Dictionary<int, List<int>> ViewedNoticePopupTableIds { get; set; } = [];
    public Dictionary<string, string> MapJson { get; set; } = [];
    public Dictionary<CurrencyType, long> Currency { get; set; } = new() {
            { CurrencyType.ContentStamina, 2 }
        };
    public List<SynchroSlot> SynchroSlots { get; set; } = [];
    public int AdditionalSynchroSlots { get; set; }
    public bool SynchroSlotCountMigrated { get; set; }

    internal bool EnsureSynchroSlots()
    {
        int academySlots = GetAcademyRewards(LessonType.SynchroDevice)
            .Sum(reward => Math.Max(0, reward.LessonRewardValue));
        bool changed = false;
        var existingSlots = SynchroSlots.Where(slot => slot.Slot > 0).Select(slot => slot.Slot).ToHashSet();
        if (!SynchroSlotCountMigrated)
        {
            int currentAllowance = 25 + academySlots + AdditionalSynchroSlots;
            bool alreadyExpanded = Enumerable.Range(1, currentAllowance).All(existingSlots.Contains);
            // Saves already expanded to the new base cannot distinguish those slots from older purchases.
            int baseAllowance = (alreadyExpanded ? 25 : 5) + academySlots;
            int existingExtras = existingSlots.Count(slot => slot > baseAllowance);
            AdditionalSynchroSlots = Math.Max(AdditionalSynchroSlots, existingExtras);
            SynchroSlotCountMigrated = true;
            changed = true;
        }

        int slotCount = 25 + academySlots + AdditionalSynchroSlots;
        var owned = Characters.Select(character => (long)character.Csn).ToHashSet();
        var assigned = new HashSet<long>();
        var visible = new Dictionary<int, SynchroSlot>();
        var displaced = new List<SynchroSlot>();
        foreach (var slot in SynchroSlots.OrderBy(slot => slot.Slot is > 0 && slot.Slot <= slotCount ? 0 : 1)
                     .ThenByDescending(slot => slot.CharacterSerialNumber != 0))
        {
            if (slot.CharacterSerialNumber != 0 &&
                (!owned.Contains(slot.CharacterSerialNumber) || !assigned.Add(slot.CharacterSerialNumber)))
            {
                slot.CharacterSerialNumber = 0;
                changed = true;
            }
            if (slot.Slot > 0 && slot.Slot <= slotCount && visible.TryAdd(slot.Slot, slot))
                continue;
            if (slot.CharacterSerialNumber != 0 || slot.AvailableAt > DateTime.UtcNow.Ticks)
                displaced.Add(slot);
            changed = true;
        }

        for (int slot = 1; slot <= slotCount; slot++)
            if (visible.TryAdd(slot, new SynchroSlot { Slot = slot }))
                changed = true;

        if (displaced.Count > 0)
        {
            var vacancies = new Queue<SynchroSlot>(visible.Values.Where(slot =>
                slot.CharacterSerialNumber == 0 && slot.AvailableAt <= DateTime.UtcNow.Ticks).OrderBy(slot => slot.Slot));
            foreach (var slot in displaced)
            {
                if (vacancies.TryDequeue(out var vacancy))
                    slot.Slot = vacancy.Slot;
                else
                {
                    slot.Slot = ++slotCount;
                    AdditionalSynchroSlots++;
                }
                visible[slot.Slot] = slot;
            }
        }

        if (changed)
            SynchroSlots = [.. visible.Values.OrderBy(slot => slot.Slot)];
        return changed;
    }

    internal int GetNextSynchroSlot()
    {
        int next = 1;
        var existing = SynchroSlots.Select(slot => slot.Slot).ToHashSet();
        while (existing.Contains(next))
            next++;
        return next;
    }

    internal SynchroSlot UnlockAdditionalSynchroSlot(int slotNumber)
    {
        AdditionalSynchroSlots++;
        var slot = new SynchroSlot { Slot = slotNumber };
        SynchroSlots.Add(slot);
        return slot;
    }
    public bool SynchroDeviceUpgraded { get; set; } = false;
    public int SynchroDeviceLevel { get; set; } = 200;
    public List<int> SynchroFoundationCharacters { get; set; } = [];
    public Dictionary<int, RecycleRoomResearchProgress> ResearchProgress { get; set; } = [];

    public ResetableData ResetableData { get; set; } = new();
    public WeeklyResetableData WeeklyResetableData { get; set; } = new();
    /// <summary>Best co-op (multi raid) damage per event, for its ranking.</summary>
    // Legacy scores have no week attached and cannot be included in weekly payouts.
    public Dictionary<int, long> MultiRaidBestDamage { get; set; } = [];
    public System.Collections.Concurrent.ConcurrentDictionary<long,
        System.Collections.Concurrent.ConcurrentDictionary<int, CoopWeeklyScore>> CoopWeeklyScores { get; set; } = new();
    public List<DbItemData> Items { get; set; } = [];
    public List<CharacterModel> Characters { get; set; } = [];
    public List<EquipmentAwakeningData> EquipmentAwakenings { get; set; } = [];
    public long[] RepresentationTeamDataNew { get; set; } = [];
    public Dictionary<int, ClearedTutorialData> ClearedTutorialDataNew { get; set; } = [];

    // Outpost buildings data
    public List<NetUserOutpostData> OutpostBuildings { get; set; } = [];

    public NetWallpaperData[] WallpaperList { get; set; } = [];
    public NetWallpaperBackground[] WallpaperBackground { get; set; } = [];
    public NetWallpaperJukeboxFavorite[] WallpaperFavoriteList { get; set; } = [];
    public NetWallpaperPlaylist[] WallpaperPlaylistList { get; set; } = [];
    public NetWallpaperJukebox[] WallpaperJukeboxList { get; set; } = [];
    public List<int> LobbyDecoBackgroundList { get; set; } = [];
    public List<int> LiveWallpaperList { get; set; } = [];

    //角色时装
    public List<int> CostumeList { get; set; } = [];

    public List<int> JukeboxThemeList { get; set; } = [];

    //个人面板
    public List<int> StickerList { get; set; } = [];
    public List<int> BackgroundList { get; set; } = [];
    public List<int> IconList { get; set; } = [];
    public List<int> FrameList { get; set; } = [];
    public Dictionary<int, DateTimeOffset> ProfileFrameAcquiredAt { get; set; } = [];
    public NetProfileFrameHistoryType ProfileFrameHistoryType { get; set; }
    public Dictionary<int, int> RepresentativeProfileFrames { get; set; } = [];
    public List<int> RecentAcquireFrameFilterTypes { get; set; } = [];

    public IEnumerable<int> GetOwnedProfileFrameIds() =>
        FrameList.Prepend(DefaultProfileFrameId).Distinct().Where(GameData.Instance.userFrameTable.ContainsKey);
    public List<int> TitleList { get; set; } = [];
    public Dictionary<long, NetUserMailData> MailDatas { get; set; } = [];       

    public Dictionary<int, NetUserTeamData> UserTeams { get; set; } = [];

    /// <summary>
    /// Stores the team the player used last for the given team type.
    /// Switching teams in the lobby is handled entirely client-side, so the only place where the
    /// server learns about the active team is ReqEnterStage / ReqClearStage, which both carry
    /// TeamNumber. Writing it back here lets the lobby restore the last used team after a restart.
    /// </summary>
    public void SetLastContentsTeamNumber(int type, int teamNumber)
    {
        if (teamNumber < 1) return;
        if (!UserTeams.TryGetValue(type, out NetUserTeamData? teamData)) return;
        if (teamData.Teams.All(t => t.TeamNumber != teamNumber)) return;
        if (teamData.LastContentsTeamNumber == teamNumber) return;
        teamData.LastContentsTeamNumber = teamNumber;
    }
    public Dictionary<int, bool> MainQuestData { get; set; } = [];
    public Dictionary<int, bool> SubQuestData { get; set; } = [];
    public int InfraCoreExp { get; set; } = 0;
    public int InfraCoreLvl { get; set; } = 1;
    public Dictionary<int, bool> InfraCoreRewardReceived { get; set; } = [];

    internal IEnumerable<InfraCoreGradeRecord> GetPendingInfraCoreRewards() =>
        GameData.Instance.InfracoreTable.Values
            .Where(grade => grade.Grade > 0 && grade.Grade <= InfraCoreLvl &&
                            grade.RewardId > 0 && !InfraCoreRewardReceived.GetValueOrDefault(grade.Grade))
            .OrderBy(grade => grade.Grade);
    public UserPointData userPointData { get; set; } = new();
    public DateTime LastLogin { get; set; } = DateTime.UtcNow;
    public DateTime BattleTime { get; set; } = DateTime.UtcNow;

    public NetOutpostBattleLevel OutpostBattleLevel { get; set; } = new() { Level = 1 };
    
    [Obsolete("This is left for compatibility purpose. Use AddTutorialPullCount(int pullCount) and GetGachaCountForType(GachaPremiumType.GachaTutorial)")]
    public int GachaTutorialPlayCount { get; set; } = 0;
    public Dictionary<int, int> GachaBannerMaxPulls { get; set; } = new();
    public HashSet<int> StepUpCompletionRewards { get; set; } = [];
    public Dictionary<int,int> GachaPityBannerExecuteCount { get; set; } = new();

    public List<int> CompletedTacticAcademyLessons { get; set; } = [];

    internal LessonRewardData[] GetAcademyRewards(LessonType type)
    {
        lock (this)
        {
            var lessons = GameData.Instance.TacticAcademyLessons;
            return CompletedTacticAcademyLessons.Distinct()
                .Select(id => lessons.GetValueOrDefault(id))
                .Where(lesson => lesson?.LessonType == type)
                .SelectMany(lesson => lesson!.LessonReward ?? [])
                .ToArray();
        }
    }
    public List<int> CompletedSideStoryStages { get; set; } = [];
    public HashSet<int> ClaimedSideStoryRecommendations { get; set; } = [];
    public List<int> ViewedSideStoryStages { get; set; } = [];
    public List<int> ClearedOutpostScenarioIds { get; set; } = [];

    public List<int> Memorial { get; set; } = [];
    public List<int> JukeboxBgm { get; set; } = [];
    public List<int> ClaimedJukeboxRewardTriggers { get; set; } = [];
    public List<NetUserFavoriteItemData> FavoriteItems { get; set; } = [];

    public List<NetUserFavoriteItemQuestData> FavoriteItemQuests { get; set; } = [];
    public Dictionary<CorporationTowerType, int> TowerProgress { get; set; } = [];    

    public JukeBoxSetting LobbyMusic { get; set; } = new() { Location = NetJukeboxLocation.Lobby, TableId = 2, Type = NetJukeboxBgmType.JukeboxTableId };
    public JukeBoxSetting CommanderMusic { get; set; } = new() { Location = NetJukeboxLocation.CommanderRoom, TableId = 5, Type = NetJukeboxBgmType.JukeboxTableId };
    public OutpostBuffs GetOutpostAcademyBuffs()
    {
        lock (this)
        {
            OutpostBuffs buffs = new();
            var lessons = GameData.Instance.TacticAcademyLessons;
            foreach (int lessonId in CompletedTacticAcademyLessons.Distinct())
            {
                if (!lessons.TryGetValue(lessonId, out var lesson) ||
                    lesson.LessonType != LessonType.OutpostBattle || lesson.LessonReward == null)
                    continue;

                foreach (var reward in lesson.LessonReward)
                {
                    var currency = (CurrencyType)reward.LessonRewardId;
                    if (reward.LessonRewardValue != 0 && currency is
                        (CurrencyType.Gold or CurrencyType.UserExp or CurrencyType.CharacterExp or CurrencyType.CharacterExp2))
                        buffs.GetPercentages(currency).Add(reward.LessonRewardValue);
                }
            }

            return buffs;
        }
    }
    public Dictionary<int, UnlockData> ContentsOpenUnlocked { get; set; } = [];

    public List<NetStageClearInfo> StageClearHistorys { get; set; } = [];
    public InterceptionClearHistory[] InterceptionHistory { get; set; } = [];

    public List<BadgeModel> Badges { get; set; } = [];

    public List<NetUserAttractiveData> BondInfo { get; set; } = [];
    [Obsolete]
    public List<TriggerModel> Triggers { get; set; } = [];
    public int LastTriggerId { get; set; } = 1;
    public List<int> CompletedAchievements { get; set; } = [];
    public Dictionary<int, int> RankingObjectiveRanks { get; set; } = [];
    public HashSet<int> MailedRankingFrameMilestones { get; set; } = [];
    public List<NetMessage> MessengerData { get; set; } = [];
    // Manual admin repairs only.  Keeping the original message makes a repair reversible.
    public List<MessengerRepairAuditEntry> MessengerRepairHistory { get; set; } = [];
    public ulong LastMessageId { get; set; } = 1;
    public List<NetPickedMessage> PickedMessages { get; set; } = [];
    public long LastBadgeSeq { get; set; } = 1;
    public Dictionary<int, LostSectorData> LostSectorData { get; set; } = [];

    // Event data
    public Dictionary<int, EventData> EventInfo { get; set; } = [];
    public Dictionary<int, EventStoryTicketData> EventStoryTickets { get; set; } = [];
    public Dictionary<int, LoginEventData> LoginEventInfo { get; set; } = [];
    public Dictionary<int, EventMissionData> EventMissionInfo { get; set; } = []; // key: eventId
    public Dictionary<int, EventShopBuyCountData> EventShopBuyCountInfo { get; set; } = []; // key: eventId

    // Archive unlock state. These are persisted with the rest of the user's game save.
    public List<int> UnlockedArchiveRecordIds { get; set; } = [];
    public List<int> UnlockedArchiveEventQuestIds { get; set; } = [];

    public Dictionary<int, NormalShopState> NormalShopStates { get; set; } = []; // key: shop category    
    public Dictionary<int, CashShopPackagePurchase> EventShopPurchases { get; set; } = [];

    public Dictionary<int, CashShopPackagePurchase> CashShopPackagePurchases { get; set; } = [];
    public Dictionary<int, CashShopSubscription> CashShopSubscriptions { get; set; } = [];
    public Dictionary<string, CashShopReceipt> CashShopReceipts { get; set; } = [];
    public List<NetPlaySodaEachGameInfo> ArcadePlaySodaInfoList { get; set; } = [];
    public NetArcadeMvgData ArcadeInTheMirrorData { get; set; } = new();

    public Dictionary<int, PassData> UserPassInfo = []; // user pass data, key is PassId

    public List<int> LobbyPrivateBannerIds = [];

    public Dictionary<int, GachaPaybackData> GachaPaybackData {get;set;} = new();
    public List<int> GachaDailyFreePulls { get; set; } = new();
    public Dictionary<int, int> GachaSelectupChoices { get; set; } = [];
    public Dictionary<int, int> GachaGuaranteedChoices { get; set; } = [];
    public Dictionary<int, List<int>> CashShopCustomChoices { get; set; } = [];
    public HashSet<int> CashShopCampaignClaims { get; set; } = [];
    public HashSet<int> CashShopNewbieLoginClaims { get; set; } = [];
    public Dictionary<int, DateTime> CashShopNewbiePurchases { get; set; } = [];
    public HashSet<DateOnly> CashShopNewbieAttendance { get; set; } = [];

    public bool DailyDiscountUsed { get; set; } = false;

    // solo raid data
    public Dictionary<int, SoloRaidInfo> SoloRaidData = []; // key: raidId
    public Dictionary<int, SoloRaidMuseumStageData> SoloRaidMuseumData { get; set; } = []; // key: stageId
    public Dictionary<int, RaidRushSeasonState> RaidRushSeasons { get; set; } = []; // key: event ID
    public Dictionary<int, long> ShootingRangeBestScores { get; set; } = []; // key: shooting range id
    public List<ShootingRangeLogEntry> ShootingRangeLogs { get; set; } = [];
    public Dictionary<int, List<UnionRaidPopupEntry>> UnionRaidBossPopups { get; set; } = []; // key: raid id


    //OutpostConditionTable
    public List<int> OutpostConditionList { get; set; } = [];

    // Outpost dispatch
    public int DispatchLv { get; set; } = 1;
    public int DispatchCollectionLv { get; set; } = 0;
    public int DispatchFavoriteLv { get; set; } = 0;
    public int DispatchResetCount { get; set; } = 0;
    public List<int> DispatchClearList { get; set; } = [];
    public List<NetSelectableDispatchData> SelectableDispatchData { get; set; } = [];
    public DispatchData UserDispatchData { get; set; } = new();

    public GuildData Guild { get; set; } = new();

    //解放
    public Dictionary<int, NetLiberateData> LiberateDatas { get; set; } = [];
    public long LiberateRerollDay { get; set; }
    public HashSet<string> LiberateRerolledSlots { get; set; } = [];
    public List<int> OpenLiberateTypeIdList { get; set; } = [];
    public int CurCharacterIdId { get; set; } = 0;

    // Minigame data
    public Dictionary<int,MiniGameScenarios> MiniGameScenarios { get;set;  } = new();
    public Dictionary<int, MiniGameAzxData> MiniGameAzxInfo { get; set; } = [];
    public Dictionary<int, MiniGameStoryChoice> MiniGameStoryChoice { get; set; } = [];
    public ArcadeBBQData BBQInfoData { get; set; } = new();
    public List<NetPlaySodaEachGameInfo> PlaySodaInfoData { get; set; } = [];

    public Dictionary<int, TtsDatas> TTSGameData { get; set; } = new();
    public Dictionary<int, StellarBladeDatas> StellarBladeDatas { get; set; } = new();
    public Dictionary<int, TowerDefenseData> TowerDefenseDatas { get; set; } = new();
    public ArcadeDessertRushData DessertRushData { get; set; } = new();
    public ArcadeSortOutData SortOutData { get; set; } = new();
    public ArcadePirateCafeData PirateCafeData { get; set; } = new();
    public Dictionary<int, ArcadeBtgData> BtgData { get; set; } = new();
    public DragonDungeonRunData DDRDatas { get; set; } = new();
    public Dictionary<int, RebuildEdenData> RebuildEdenDatas { get; set; } = new();
    public Dictionary<int, Nksv2Data> Nksv2Datas { get; set; } = new();
    public Dictionary<int, BubbleMarchData> BubbleMarchDatas { get; set; } = new();
    public Dictionary<int, IsLandBreakerData> IsLandBreakerDatas { get; set; } = new();

    // Jukebox
    public List<NetJukeboxPlaylist> PlayLists { get; set; } = [];
    public NetJukeboxFavorite FavoriteSongs { get; set; } = new();

    // Character Wishlist
    public List<CharacterWishlistData> CharacterWishlist { get; set; } = [];

    // Profile Cards
    public List<int> ProfileCardsData { get; set; } = [];
    public ProfileCardDecorationLayout ProfileCardDecoration { get; set; } = new();
    public Dictionary<int, byte[]> ProfileCardPresets { get; set; } = [];
    public int RepresentativeProfileCardSlot { get; set; }
    public HashSet<int> ProfileCardBookmarks { get; set; } = [];
    
    public TriggerModelNew AddTrigger(Trigger type, int value, int conditionId = 0, bool logToConsole = false)
    {
        using var ctx = GameContext.CreateNew();
        TriggerModelNew t = new()
        {
            Type = type,
            ConditionId = conditionId,
            CreatedAt = TriggerModelNew.GetStoredTimestamp(DateTime.UtcNow),
            Value = value
        };

        var gameUser = ctx.Users.Find(ID) ?? throw new InvalidDataException("user not found in Users table");
        gameUser.Triggers.Add(t);
        ctx.SaveChanges();

        // Messenger creation must evaluate the exact trigger that was just
        // persisted. Passing only the trigger type can miss conditions whose
        // ConditionId/Value are specific to this event.
        MessengerMessageCreator.OnTriggerAdded(this, t, logToConsole);

        return t;
    }

    /// <summary>
    /// Merges materials split across several stacks into one stack each. Most handlers only look
    /// at the first stack, so a split material showed far less than the player owns.
    /// Returns true when something was merged.
    /// </summary>
    public bool MergeMaterialStacks()
    {
        bool changed = false;
        foreach (var group in Items
            .Where(i => i.Csn == 0 && GameData.Instance.itemMaterialTable.ContainsKey(i.ItemType))
            .GroupBy(i => i.ItemType)
            .Where(g => g.Count() > 1)
            .ToList())
        {
            DbItemData keep = group.First();
            foreach (DbItemData extra in group.Skip(1))
            {
                keep.Count += extra.Count;
                Items.Remove(extra);
            }
            changed = true;
        }
        return changed;
    }

    public BadgeModel AddBadge(BadgeContents type, string location)
    {
        // generate unique badge SEQ

        var badge = new BadgeModel()
        {
            BadgeContent = type,
            Location = location,
            BadgeGuid = Guid.NewGuid().ToString(),
            Seq = LastBadgeSeq++
        };

        Badges.Add(badge);

        return badge;
    }


    public void AddUnique<T>(List<T> list, T item)
    {
        if (!list.Contains(item))
        {
            list.Add(item);
        }
    }

    public void SetQuest(int tId, bool ReceivedReward)
    {
        if (!MainQuestData.TryAdd(tId, ReceivedReward))
        {
            MainQuestData[tId] = ReceivedReward;
            return;
        }
    }

    public void SetSubQuest(int tId, bool ReceivedReward)
    {
        if (!SubQuestData.TryAdd(tId, ReceivedReward))
        {
            SubQuestData[tId] = ReceivedReward;
            return;
        }
    }

    public int GenerateUniqueItemId()
    {
        var num = Rng.RandomId();

        while (Items.Any(x => x.Isn == num))
        {
            num = Rng.RandomId();
        }

        return num;
    }
    public int GenerateUniqueCharacterId()
    {
        var num = Rng.RandomId();

        while (Characters.Any(x => x.Csn == num))
        {
            num = Rng.RandomId();
        }

        return num;
    }
    public bool IsStageCompleted(int Id)
    {
        foreach (var item in FieldInfoNew)
        {
            if (item.Value.CompletedStages.Contains(Id))
            {
                return true;
            }
        }

        return false;
    }

    public long GetCurrencyVal(CurrencyType type)
    {
        if (Currency.TryGetValue(type, out long value))
            return value;
        else
        {
            Currency.Add(type, 0);
            return 0;
        }
    }
    public void AddCurrency(CurrencyType type, long val)
    {
        if (!Currency.TryAdd(type, val)) Currency[type] += val;
    }
    public bool SubtractCurrency(CurrencyType type, long val)
    {
        if (type == CurrencyType.FreeCash)
        {
            if (Currency.ContainsKey(type))
            {
                if (Currency[type] < val)
                {
                    long diff = val - Currency[type];
                    if (Currency.ContainsKey(CurrencyType.ChargeCash))
                    {
                        if (Currency[CurrencyType.ChargeCash] > diff)
                        {
                            Currency[type] = 0;
                            Currency[CurrencyType.ChargeCash] -= diff;
                            return true;
                        }
                        else
                        {
                            return false;
                        }
                    }
                }
            }
        }
        if (Currency.ContainsKey(type)) Currency[type] -= val;
        else return false;

        if (Currency[type] < 0)
        {
            Currency[type] += val;
            return false;
        }
        return true;
    }
    public bool CanSubtractCurrency(CurrencyType type, long val)
    {
        if (Currency.ContainsKey(type))
        {
            if (Currency[type] >= val) return true;
            else return false;
        }
        else
        {
            if (val == 0) return true;
            else return false;
        }
    }

    public bool HasCharacter(int c)
    {
        // Step 1: Get the 'NameCode' of the input character with Tid 'c'
        if (GameData.Instance.CharacterTable.TryGetValue(c, out var inputCharacterRecord))
        {
            int targetNameCode = inputCharacterRecord.NameCode;
            // Step 2: Find all character IDs in 'characterTable' that have the same 'NameCode'
            var matchingCharacterIds = GameData.Instance.CharacterTable.Where(kvp => kvp.Value.NameCode == targetNameCode).Select(kvp => kvp.Key).ToHashSet();

            // Step 3: Check if any of your owned characters have a 'Tid' in the set of matching IDs
            return Characters.Any(ownedCharacter => matchingCharacterIds.Contains(ownedCharacter.Tid));

        }
        else
        {   // The character with Tid 'c' does not exist in 'characterTable'
            return false;
        }
    }

    public CharacterModel? GetCharacter(int c)
    {
        // Step 1: Get the 'NameCode' of the input character with Tid 'c'
        if (GameData.Instance.CharacterTable.TryGetValue(c, out var inputCharacterRecord))
        {
            int targetNameCode = inputCharacterRecord.NameCode;
            // Step 2: Find all character IDs in 'characterTable' that have the same 'NameCode'
            var matchingCharacterIds = GameData.Instance.CharacterTable.Where(kvp => kvp.Value.NameCode == targetNameCode).Select(kvp => kvp.Key).ToHashSet();

            // Step 3: Check if any of your owned characters have a 'Tid' in the set of matching IDs
            return Characters.Where(ownedCharacter => matchingCharacterIds.Contains(ownedCharacter.Tid)).FirstOrDefault();

        }
        else
        {   // The character with Tid 'c' does not exist in 'characterTable'
            return null;
        }
    }

    public CharacterModel? GetCharacterBySerialNumber(long value)
    {
        if (value == 0) return null;
        return Characters.Where(x => x.Csn == value).FirstOrDefault();
    }

    internal bool GetSynchro(long csn)
    {
        if (csn == 0)
            return false;

        return SynchroSlots.Any(slot => slot.CharacterSerialNumber == csn) ||
            (SynchroDeviceUpgraded && SynchroFoundationCharacters.Any(id => id == csn));
    }

    internal bool TryRegisterSynchro(SynchroSlot slot, long csn)
    {
        if (slot.CharacterSerialNumber != 0 || slot.AvailableAt > DateTime.UtcNow.Ticks ||
            GetCharacterBySerialNumber(csn) == null || GetSynchro(csn) ||
            GetSynchroStandardCharacters().Any(character => character.Csn == csn))
            return false;

        slot.CharacterSerialNumber = csn;
        return true;
    }

    internal int GetSynchroMaxLevel()
    {
        int highestLevel = Characters.Count > 0 ? Characters.Max(character => character.Level) : 0;
        int totalLimitBreaks = Characters.Sum(character => Math.Min(character.Grade, 3));
        return (int)(highestLevel + Characters.Count + totalLimitBreaks * 1.334);
    }
    internal int GetCharacterLevel(int csn)
    {
        var c = GetCharacterBySerialNumber(csn) ?? throw new Exception("failed to lookup character");
        return GetCharacterLevel(csn, c.Level);
    }
    internal int GetCharacterLevel(int csn, int characterLevel)
    {
        return GetSynchro(csn) ? Math.Max(characterLevel, GetSynchroLevel()) : characterLevel;
    }

    internal CharacterModel[] GetSynchroStandardCharacters()
    {
        if (SynchroDeviceUpgraded && SynchroFoundationCharacters.Count > 0)
            return SynchroFoundationCharacters.Select(csn => GetCharacterBySerialNumber(csn))
                .OfType<CharacterModel>().ToArray();

        var registered = SynchroSlots.Select(slot => slot.CharacterSerialNumber).ToHashSet();
        return Characters.Where(character => !registered.Contains(character.Csn))
            .OrderByDescending(character => character.Level)
            .ThenByDescending(character => character.GetLevelCap())
            .ThenByDescending(character => Math.Min(character.Grade, 3))
            .Take(5)
            .ToArray();
    }

    internal int GetSynchroLevel()
    {
        if (SynchroDeviceUpgraded)
            return SynchroDeviceLevel;
        var standard = GetSynchroStandardCharacters();
        return standard.Length == 5 ? standard[^1].Level : 1;
    }

    internal int GetMaxAttractiveLevel(int nameCode)
    {
        int maxStars = 0;
        foreach (var c in Characters)
        {
            if (GameData.Instance.CharacterTable.TryGetValue(c.Tid, out var cr) && cr.NameCode == nameCode)
            {
                int stars = Math.Min(c.Grade, 3);
                if (stars > maxStars) maxStars = stars;
            }
        }
        int cap = 10 + Math.Min(maxStars, 2) * 10;
        foreach (var kvp in GameData.Instance.CharacterTable.Values)
        {
            if (kvp.NameCode == nameCode && (kvp.Corporation == CorporationType.PILGRIM || kvp.CorporationSubType == CorporationSubType.OVERSPEC) && maxStars >= 3)
            {
                cap = 40;
                break;
            }
        }
        return cap;
    }

    /// <summary>
    /// Removes the specified amount of items by their ID. Returns the amount of items removed.
    /// </summary>
    /// <param name="isn"></param>
    /// <param name="count"></param>
    /// <returns></returns>
    public int RemoveItemBySerialNumber(long isn, int count)
    {
        int removed = 0;
        foreach (var item in Items.ToList())
        {
            if (count == 0)
                break;

            if (item.Isn == isn)
            {
                removed++;
                item.Count -= count;

                if (item.Count < 0)
                {
                    item.Count = 0;
                }
            }
        }

        return removed;
    }

    public NetMessage CreateMessage(MessengerDialogRecord r, int state = 0)
    {
        var msg = new NetMessage()
        {
            ConversationId = r.ConversationId,
            CreatedAt = DateTime.UtcNow.Ticks,
            MessageId = r.Id,
            Seq = (long)LastMessageId++,
            State = state
        };
        MessengerData.Add(msg);
        return msg;
    }

    public NetMessage CreateMessage(string conversationId, string messageId, int state = 0)
    {
        var msg = new NetMessage()
        {
            ConversationId = conversationId,
            CreatedAt = DateTime.UtcNow.Ticks,
            MessageId = messageId,
            Seq = (long)LastMessageId++,
            State = state
        };
        MessengerData.Add(msg);
        return msg;
    }

    internal static DateOnly GetDailyMissionDay(DateTime utcNow) =>
        DateOnly.FromDateTime(utcNow.AddHours(-JsonDb.Instance.ResetHourUtcTime));

    private bool ShouldResetUser() => LastReset == default ||
        GetDailyMissionDay(LastReset) < GetDailyMissionDay(DateTime.UtcNow);

    private bool ShouldResetWeekly(DateTime utcNow) =>
        LastWeeklyReset < GetWeeklyResetTime(utcNow, DayOfWeek.Tuesday);

    // Tuesday at 05:00 in the Global client (UTC+9) is Monday at 20:00 UTC.
    internal static DateTime GetWeeklyMissionResetTime(DateTime utcNow) =>
        GetWeeklyResetTime(utcNow, DayOfWeek.Monday);

    private static DateTime GetWeeklyResetTime(DateTime utcNow, DayOfWeek weekday)
    {
        int daysSinceReset = ((int)utcNow.DayOfWeek - (int)weekday + 7) % 7;
        DateTime resetTime = utcNow.Date.AddDays(-daysSinceReset).AddHours(JsonDb.Instance.ResetHourUtcTime);
        return utcNow < resetTime ? resetTime.AddDays(-7) : resetTime;
    }

    /*public void ResetDataIfNeeded()
    {
        if (!ShouldResetUser()) return;

        Logging.WriteLine("Resetting user...", LogType.Warning);

        LastReset = DateTime.UtcNow;
        ResetableData = new();
        JsonDb.Save();
    }*/

    private int GetDailyCounselLimit()
    {
        var grade = GameData.Instance.GetInfracoreGrade(InfraCoreLvl);
        // FunctionList[2] stores the Infra Core bonus to daily Advise attempts.
        int bonus = grade?.FunctionList?.ElementAtOrDefault(2)?.Function ?? 0;
        return BaseDailyCounselCount + Math.Clamp(bonus, 0, 7);
    }

    public int GetDailyCounselCount()
    {
        int limit = GetDailyCounselLimit();
        if (!UnlimitedAdvise && ResetableData.DailyCounselCount.TryGetValue(1, out int remaining))
        {
            int previousLimit = ResetableData.DailyCounselLimitAtLastUpdate ?? limit;
            return Math.Clamp(remaining + limit - previousLimit, 0, limit);
        }

        return limit;
    }

    internal bool CanCounselToday(int nameCode) =>
        UnlimitedAdvise || (GetDailyCounselCount() > 0 && !ResetableData.CounseledNikkesToday.Contains(nameCode));

    internal void SetUnlimitedAdvise(bool enabled)
    {
        lock (this)
        {
            if (UnlimitedAdvise == enabled)
                return;

            ResetData();
            ResetableData.DailyCounselCount[1] = GetDailyCounselLimit();
            ResetableData.DailyCounselLimitAtLastUpdate = ResetableData.DailyCounselCount[1];
            UnlimitedAdvise = enabled;
        }
    }

    // Call while holding the user's lock so the session and its cost are saved together.
    internal bool TryConsumeDailyCounsel(int nameCode)
    {
        if (!CanCounselToday(nameCode))
            return false;

        if (!UnlimitedAdvise)
        {
            ResetableData.DailyCounselCount[1] = GetDailyCounselCount() - 1;
            ResetableData.DailyCounselLimitAtLastUpdate = GetDailyCounselLimit();
        }

        ResetableData.CounseledNikkesToday.Add(nameCode);
        return true;
    }

    public void ResetDataIfNeeded()
    {
        lock (this)
            ResetData();
    }

    private void ResetData()
    {
        DateTime now = DateTime.UtcNow;
        bool needsSave = ResetWeeklyMissions(GetWeeklyMissionResetTime(now), now);
        int arenaVouchers = JsonDb.Instance.DailyArenaExchangeVouchers;
        var day = GetDailyMissionDay(now);
        if (arenaVouchers > 0 && LastArenaVoucherGrantDay < day)
        {
            AddCurrency(CurrencyType.ArenaChip, arenaVouchers);
            LastArenaVoucherGrantDay = day;
            needsSave = true;
        }
        int seasonVouchers = JsonDb.Instance.ArenaSeasonExchangeVouchers;
        if (seasonVouchers > 0)
        {
            const int seasonLengthDays = 14;
            if (ArenaVoucherSeasonStartDay == default)
            {
                ArenaVoucherSeasonStartDay = day;
                needsSave = true;
            }
            int completedSeasons = (day.DayNumber - ArenaVoucherSeasonStartDay.DayNumber) / seasonLengthDays;
            if (completedSeasons > 0)
            {
                AddCurrency(CurrencyType.ArenaChip, (long)completedSeasons * seasonVouchers);
                ArenaVoucherSeasonStartDay = ArenaVoucherSeasonStartDay.AddDays(completedSeasons * seasonLengthDays);
                needsSave = true;
            }
        }
        if (InfraCoreExp > 0)
        {
            int correctLvl = GameData.Instance.GetInfraCoreLev(InfraCoreExp);
            if (InfraCoreLvl < correctLvl)
            {
                InfraCoreLvl = correctLvl;
                needsSave = true;
            }
        }

        var infracore = GameData.Instance.GetInfracoreGrade(InfraCoreLvl);


        // Check weekly reset
        if (ShouldResetWeekly(now))
        {
            Logging.WriteLine("Resetting weekly user data...", LogType.Warning);

            LastWeeklyReset = now;
            var currentSeasonData = ResetableData.SimRoomData.CurrentSeasonData;
            currentSeasonData.LatestOption = new();
            ResetableData = new()
            {
                DailyCounselCount = ResetableData.DailyCounselCount,
                DailyCounselLimitAtLastUpdate = ResetableData.DailyCounselLimitAtLastUpdate,
                CounseledNikkesToday = ResetableData.CounseledNikkesToday,
                InterceptionTickets = ResetableData.InterceptionTickets,
                InterceptionAttempts = ResetableData.InterceptionAttempts with { AnomalousDamage = [] },
                TowerCount = ResetableData.TowerCount,
                PendingTowerAttempt = ResetableData.PendingTowerAttempt,
                SimRoomData = new()
                {
                    // Retain old LegacyBuffs data and currentSeason data
                    CurrentDifficulty = ResetableData.SimRoomData.CurrentDifficulty,
                    CurrentChapter = ResetableData.SimRoomData.CurrentChapter,
                    CurrentSeasonData = currentSeasonData,
                }
            };

            // Weekly stamina reset: base 2 + InfraCore bonus (FL[4] = StaminaMaxCount)
            if (infracore != null)
                Currency[CurrencyType.ContentStamina] = 2 + infracore.FunctionList[4].Function;

            needsSave = true;
        }

        // Check daily reset
        if (ShouldResetUser())
        {
            Logging.WriteLine("Resetting daily user data...", LogType.Warning);

            LastReset = DateTime.UtcNow;
            ResetableData = new()
            {
                InterceptionTickets = JsonDb.Instance.MaxInterceptionCount,
                InterceptionAttempts = new()
                {
                    AnomalousDamage = ResetableData.InterceptionAttempts.AnomalousDamage,
                    LastClosedNormalBattleAt = Math.Max(ResetableData.InterceptionAttempts.LastClosedNormalBattleAt,
                        ResetableData.InterceptionAttempts.PendingNormalBattle?.EnteredAt ?? 0)
                },
                SimRoomData = new()
                {
                    LegacyBuffs = ResetableData.SimRoomData.LegacyBuffs, // Retain old LegacyBuffs data
                    CurrentDifficulty = ResetableData.SimRoomData.CurrentDifficulty,
                    CurrentChapter = ResetableData.SimRoomData.CurrentChapter,
                    CurrentSeasonData = ResetableData.SimRoomData.CurrentSeasonData,
                }
            };

            DispatchResetCount = 0;
            ResetableData.DispatchCount = GetDispatchCount() + GetInfraCoreDispatchBonus();
            ResetableData.DailyCounselCount[1] = GetDailyCounselLimit();
            ResetableData.DailyCounselLimitAtLastUpdate = ResetableData.DailyCounselCount[1];
            GachaDailyFreePulls.Clear();
            DailyDiscountUsed = false;

            needsSave = true;
        }


        if (ResetableData.InterceptionAttempts.AnomalousTickets is int legacyAnomalousTickets)
        {
            const int legacyLimit = InterceptionAttemptState.LegacyMaxAnomalousTickets;
            int spentInAnomaly = legacyLimit - Math.Clamp(legacyAnomalousTickets, 0, legacyLimit);
            int remainingNormalTickets = Math.Clamp(ResetableData.InterceptionTickets, 0, JsonDb.Instance.MaxInterceptionCount);
            ResetableData.InterceptionTickets = Math.Max(0, remainingNormalTickets - spentInAnomaly);
            ResetableData.InterceptionAttempts = ResetableData.InterceptionAttempts with { AnomalousTickets = null };
            needsSave = true;
        }

        if (needsSave)
        {
            JsonDb.Save();
        }
    }

    private bool ResetWeeklyMissions(DateTime weekStart, DateTime now)
    {
        if (WeeklyResetableData.WeekStartedAt == weekStart)
            return false;

        // A save already reset at the old Tuesday boundary belongs to this week.
        DateTime oldWeekStart = GetWeeklyResetTime(now, DayOfWeek.Tuesday);
        if (oldWeekStart > weekStart && WeeklyResetableData.WeekStartedAt == oldWeekStart)
        {
            WeeklyResetableData.WeekStartedAt = weekStart;
            return true;
        }

        if (WeeklyResetableData.WeekStartedAt == default &&
            WeeklyResetableData.CompletedWeeklyMissions.Count > 0)
        {
            // Legacy saves didn't date individual claims. Preserve the list if there
            // is evidence of a claim this week, so upgrading cannot grant it twice.
            using var context = GameContext.CreateNew();
            long startTicks = TriggerModelNew.GetStoredTimestamp(weekStart);
            if (context.Triggers.Any(trigger => trigger.UserId == ID &&
                trigger.Type == Trigger.PointRewardWeekly && trigger.Value > 0 &&
                trigger.CreatedAt >= startTicks))
            {
                WeeklyResetableData.WeekStartedAt = weekStart;
                return true;
            }
        }

        WeeklyResetableData = new() { WeekStartedAt = weekStart };
        return true;
    }
    public int GetDateDay()
    {
        // +4 每天4点重新计算 yyyyMMdd
        DateTime dateTime = DateTime.UtcNow.AddHours(4);
        return dateTime.Year * 10000 + dateTime.Month * 100 + dateTime.Day;
    }

    internal int GetInfraCoreDispatchBonus() => GameData.Instance.GetInfracoreGrade(InfraCoreLvl)
        ?.FunctionList?.ElementAtOrDefault(1)?.Function ?? 0;

    public int GetDispatchCount()
    {

        int dis1 = GameData.Instance.DispatchBoardTable.Values
            .Where(x => x.DispatchType == DispatchType.Dispatch && x.DispatchBoardLv == DispatchLv).FirstOrDefault()?.DispatchMax ?? 0;
        int dis2 = GameData.Instance.DispatchBoardTable.Values.Where(x => x.DispatchType == DispatchType.DispatchCollection && x.DispatchBoardLv == DispatchCollectionLv).FirstOrDefault()?.DispatchMax ?? 0;
        int dis3 = GameData.Instance.DispatchBoardTable.Values
            .Where(x => x.DispatchType == DispatchType.DispatchFavorite && x.DispatchBoardLv == DispatchFavoriteLv).FirstOrDefault()?.DispatchMax ?? 0;

        return dis1 + dis2 + dis3;
    }
    public static int GenerateMsn()
    {
        long timestamp = DateTime.UtcNow.Ticks;
        int seed = (int)(timestamp & 0x7FFFFFFF) ^ (int)(timestamp >> 32);
        var random = new Random(seed);
        return random.Next(100000000, 1000000000);
    }

    /// <summary>
    /// Returns the list of characters from the user's wishlist.
    /// </summary>
    /// <param name="bannerId">Optional banner ID. This will generally always be 1</param>
    /// <returns></returns>
    public List<CharacterRecord> GetWishlistCharacters(int bannerId = 1)
    {
        return CharacterWishlist.Where(character => character.BannerId == bannerId).Select(character => GameData.Instance.CharacterTable[character.CharacterId]).ToList();
    }

    /// <summary>
    /// Used to add to the pull count. Can be used for stats, trigerring wishlist unlock, etc.
    /// </summary>
    /// <param name="bannerID"></param>
    /// <param name="pullCount"></param>
    public void AddGachaPullCount(int bannerID, int pullCount)
    {
        var premiumbanner = GameData.Instance.gachaTypes.Where(gt => gt.Value.Type == GachaPremiumType.GachaPremium).Select(gt => gt.Key).First();

        if (bannerID == premiumbanner)
        {
            AddTrigger(Trigger.GachaPremium, pullCount);
        }

        if (GachaBannerMaxPulls.ContainsKey(bannerID))
            GachaBannerMaxPulls[bannerID] = GachaBannerMaxPulls[bannerID] + pullCount;
        else
            GachaBannerMaxPulls.Add(bannerID, pullCount);
    }

    public void AddTutorialPullCount(int pullCount)
    {
        var bannerID = GameData.Instance.gachaTypes.Where(gt => gt.Value.Type == GachaPremiumType.GachaTutorial).Select(gt => gt.Key).First();
        AddGachaPullCount(bannerID, pullCount);
    }

    internal void RecordGachaRecruitment(int bannerId, int pullCount)
    {
        if (pullCount <= 0)
            return;

        lock (this)
        {
            AddGachaPullCount(bannerId, pullCount);
            AddTrigger(TriggerModelNew.RecordedRecruitment, pullCount);
        }
    }

    /// <summary>
    /// Adds pulls to the standard banner counter. Same as using  AddGachaPullCount(1, int pullCount)
    /// </summary>
    /// <param name="pullCount"></param>
    public void AddPremiumPullCount(int pullCount)
    {
        var bannerID = GameData.Instance.gachaTypes.Where(gt => gt.Value.Type == GachaPremiumType.GachaPremium).Select(gt => gt.Key).First();
        AddGachaPullCount(bannerID, pullCount);
    }

    public int GetGachaCountForType(GachaPremiumType gachaType)
    {
        var bannerIDs = GameData.Instance.gachaTypes.Where(gt => gt.Value.Type == gachaType).Select(gt => gt.Key).ToList();

        return GachaBannerMaxPulls.Where(p => bannerIDs.Contains(p.Key)).Sum(p => p.Value);
    }

    public int GetGachaTotalCount()
    {
        return GachaBannerMaxPulls.Sum(p => p.Value);
    }

    /// <summary>
    /// Adds to the pity counter for the specified banner.
    /// </summary>
    /// <param name="pityBannerID">Default to 101. Bonus Recruit</param>
    /// <param name="pullCount">Should always be one but just in case, this is customizable</param>
    public void AddPityExecuteCount(int pityBannerID = 101, int pullCount = 1)
    {
        var pityBanner = GameData.Instance.GachaPityRecords[pityBannerID];

        if (GachaPityBannerExecuteCount.ContainsKey(pityBannerID))
        {
            GachaPityBannerExecuteCount[pityBannerID] = GachaPityBannerExecuteCount[pityBannerID] + pullCount;
        }
        else
        {
            GachaPityBannerExecuteCount.Add(pityBannerID, pullCount);
        }
    }
}

public class MessengerRepairAuditEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Action { get; set; } = "";
    public string Note { get; set; } = "";
    public NetMessage Message { get; set; } = new();
}
