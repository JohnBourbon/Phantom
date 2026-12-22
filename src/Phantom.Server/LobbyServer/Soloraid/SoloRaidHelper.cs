using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using Google.Protobuf.Collections;
using log4net;
using Newtonsoft.Json;

namespace Phantom.Server.LobbyServer.Soloraid;

public class SoloRaidHelper
{
    private static readonly ILog log = LogManager.GetLogger(typeof(SoloRaidHelper));

    private const int DailyLimit = 3;
    private const int MaxTeams = 5;

    private static SoloRaidPresetRecord? GetPreset(int raidId, int level) =>
        GameData.Instance.SoloRaidManagerTable.TryGetValue(raidId, out var manager)
            ? GameData.Instance.SoloRaidPresetTable.Values.FirstOrDefault(row =>
                row.PresetGroupId == manager.MonsterPreset && row.WaveOrder == level)
            : null;

    public static bool EnterBattle(User user, int raidId, int level, int team, SoloRaidType type)
    {
        lock (user)
        {
            int activeRaidId = GetRaidId();
            if (!IsOpen)
                return false;
            if (raidId != 0 && raidId != activeRaidId)
                return false;

            var attempt = GetSoloRaidLevelData(GetSoloRaidData(user, activeRaidId), level, type, true);
            if (attempt == null || attempt.RaidJoinCount >= MaxTeams || attempt.UsedTeams.Contains(team))
                return false;

            attempt.PendingTeam = team;
            JsonDb.Save();
            return true;
        }
    }

    /// <summary>
    /// Open a solo raid
    /// </summary>
    public static int OpenSoloRaid(User user, int raidId, int raidLevel, SoloRaidType type = SoloRaidType.Normal)
    {
        if (raidId == 0) raidId = GetRaidId();

        var preset = GetPreset(raidId, raidLevel);
        if (!IsOpen || raidId != GetRaidId() || preset == null)
            return -1;

        var raid = GetSoloRaidData(user, raidId, isAdd: true)!;
        int count = type == SoloRaidType.Trial ? raid.TrialCount : raid.RaidOpenCount;
        if (GetSoloRaidLevelData(raid, raidLevel, type, true) != null)
            return count;

        if ((type == SoloRaidType.Normal && (count >= DailyLimit ||
                raidLevel > GetLastClearLevelId(user, raidId) + 1)) ||
            (type == SoloRaidType.Trial && (count >= DailyLimit ||
                GetLastClearLevelId(user, raidId) < raidLevel - 1)))
            return -1;

        var statEnhanceId = GetStatEnhanceIdByWave(preset.Wave); // Get the stat enhance id for the wave
        if (statEnhanceId == 0) return -1; // If the stat enhance id is 0, exit

        // Get the stat enhance data for the raid level
        var statEnhance = GameData.Instance.MonsterStatEnhanceTable.Values.Where(m => m.Lv == preset.MonsterStageLv && m.GroupId == statEnhanceId);
        log.Debug($"Fond MonsterStatEnhance: Lv: {preset.MonsterStageLv}, GroupId: {statEnhanceId}, MonsterStatEnhance: {JsonConvert.SerializeObject(statEnhance)}");

        var levelHp = statEnhance.Sum(m => m.LevelHp); // Monster level hp = statEnhance.Sum(m => m.LevelHp)

        if (levelHp <= 0) return -1;

        switch (type)
        {
            case SoloRaidType.Normal:
                raid.RaidOpenCount++; // If the raid is a normal raid, increment the raid open count
                break;
            case SoloRaidType.Trial:
                raid.TrialCount++; // If the raid is a trial raid, increment the trial count
                break;
            case SoloRaidType.Practice:
                break;
            default:
                Logging.Warn($"Unknown SoloRaidType: {type}");
                break;
        }

        var level = GetSoloRaidLevelData(raid, raidLevel, type, isOpen: true);
        // Reset the level data
        if (level != null)
        {
            raid.SoloRaidLevels.Remove(level);
        }
        level = new SoloRaidLevelData
        {
            RaidLevel = raidLevel,
            OpenedOnDay = raid.LastDateDay,
            Hp = levelHp,
            Type = type,
            Status = SoloRaidStatus.Alive,
            IsClear = false,
            IsOpen = true,
        };
        raid.SoloRaidLevels.Add(level);

        user.SoloRaidData[raidId] = raid;
        return type == SoloRaidType.Trial ? raid.TrialCount : raid.RaidOpenCount;
    }

    public static void CloseSoloRaid(User user, int raidId, int raidLevel, SoloRaidType type = SoloRaidType.Normal)
    {
        Logging.WriteLine($"CloseSoloRaid: raidId: {raidId}, raidLevel: {raidLevel}, type: {type}");
        if (raidId == 0) raidId = GetRaidId();

        var raid = GetSoloRaidData(user, raidId, isAdd: false);
        var level = GetSoloRaidLevelData(raid, raidLevel, type, isOpen: true);
        if (raid == null || level == null)
            return;

        if (level.RaidJoinCount == 0 && level.OpenedOnDay == raid.LastDateDay)
        {
            if (type == SoloRaidType.Normal) raid.RaidOpenCount = Math.Max(0, raid.RaidOpenCount - 1);
            if (type == SoloRaidType.Trial) raid.TrialCount = Math.Max(0, raid.TrialCount - 1);
        }
        raid.SoloRaidLevels.Remove(level);
        if (type == SoloRaidType.Trial && level.TotalDamage > 0)
        {
            // If the raid is a trial raid and the level is not null, check if the level is the highest damage level
            // If the current level's damage is higher than the previous level, update the status and remove the old level
            level.Status = SoloRaidStatus.Kill;
            level.IsClear = true;
            level.IsOpen = false;
            var oldLevel = GetSoloRaidLevelData(raid, raidLevel, SoloRaidType.Trial, isOpen: false);
            if (oldLevel is null)
            {
                raid.SoloRaidLevels.Add(level);
            }
            else if (level.TotalDamage > oldLevel.TotalDamage)
            {
                raid.SoloRaidLevels.Remove(oldLevel);
                raid.SoloRaidLevels.Add(level);
            }
        }
        user.SoloRaidData[raidId] = raid;
        JsonDb.Save();
    }

    /// <summary>
    /// Gets the user solo raid info
    /// </summary>
    public static NetUserSoloRaidInfo GetUserSoloRaidInfo(User user)
    {
        int SoloRaidManagerTid = GetRaidId();
        NetUserSoloRaidInfo info = new()
        {
            SoloRaidManagerTid = SoloRaidManagerTid,
            LastClearLevel = 0, // set the last clear level
            RaidOpenCount = 0, // set the raid open count
            Period = GetSoloRaidPeriod(),
        };

        var raidData = GetSoloRaidData(user, SoloRaidManagerTid);
        if (raidData is null) return info;
        info.RaidOpenCount = raidData.RaidOpenCount;

        int lastClearLevel = GetLastClearLevelId(user, SoloRaidManagerTid);
        info.LastClearLevel = lastClearLevel;

        var openLevelData = raidData.SoloRaidLevels.Where(r => r.IsOpen).OrderBy(x => x.RaidLevel).FirstOrDefault();
        if (openLevelData is not null) info.LastOpenRaid = new NetSoloRaid { Level = openLevelData.RaidLevel, Type = openLevelData.Type };

        var trialLevelData = GetSoloRaidLevelData(raidData, 8, SoloRaidType.Trial);
        if (trialLevelData is null) return info;

        info.TrialCount = raidData.TrialCount;
        info.TrialDamage = trialLevelData.TotalDamage;

        return info;
    }

    public static void SetDamage(User user, ref ResSetSoloRaidDamage response, ReqSetSoloRaidDamage req)
    {
        (int rewardId, int FirstRewardId, var levelData) =
            SetDamage(user, req.RaidLevel, req.Team, req.Damage, req.AntiCheatBattleData?.WaveId ?? 0,
                req.AntiCheatBattleData?.Characters ?? [], SoloRaidType.Normal, req.BattleResult);

        if (levelData == null)
        {
            response.PeriodResult = SoloRaidPeriodResult.Failure;
            return;
        }

        if (rewardId > 0) response.Reward = RewardUtils.RegisterRewardsForUser(user, rewardId);
        if (FirstRewardId > 0) response.FirstClearReward = RewardUtils.RegisterRewardsForUser(user, FirstRewardId);

        response.Info = new NetNormalSoloRaid
        {
            Level = req.RaidLevel,
            Hp = levelData.Hp - levelData.TotalDamage,
        };

        response.RaidJoinCount = levelData.RaidJoinCount;
        response.Status = levelData.Status;
        response.PeriodResult = SoloRaidPeriodResult.Success;
        response.JoinData = GetJoinData(levelData);
    }

    public static void SetDamagePractice(User user, ref ResSetSoloRaidPracticeDamage response, ReqSetSoloRaidPracticeDamage req)
    {
        (_, _, var levelData) =
            SetDamage(user, req.RaidLevel, req.Team, req.Damage, req.AntiCheatBattleData?.WaveId ?? 0,
                req.AntiCheatBattleData?.Characters ?? [], SoloRaidType.Practice, 0);

        response.PeriodResult = levelData == null ? SoloRaidPeriodResult.Failure : SoloRaidPeriodResult.Success;
        levelData ??= GetSoloRaidLevelData(GetSoloRaidData(user, GetRaidId()), req.RaidLevel, SoloRaidType.Practice, isOpen: true);
        if (levelData == null)
            return;

        response.Info = new NetPracticeSoloRaid
        {
            Level = req.RaidLevel,
            Hp = levelData.Hp - levelData.TotalDamage,
        };

        response.RaidJoinCount = levelData.RaidJoinCount;
        response.Status = levelData.Status;
        response.JoinData = GetJoinData(levelData);
    }

    public static void SetDamageTrial(User user, ref ResSetSoloRaidTrialDamage response, ReqSetSoloRaidTrialDamage req)
    {
        (_, _, var levelData) =
            SetDamage(user, req.RaidLevel, req.Team, req.Damage, req.AntiCheatBattleData?.WaveId ?? 0,
                req.AntiCheatBattleData?.Characters ?? [], SoloRaidType.Trial, 0);

        if (levelData == null)
        {
            response.PeriodResult = SoloRaidPeriodResult.Failure;
            return;
        }

        response.Info = new NetTrialSoloRaid
        {
            Level = req.RaidLevel,
            Damage = levelData.TotalDamage,
        };

        response.RaidJoinCount = levelData.RaidJoinCount;
        response.Status = levelData.Status;
        response.PeriodResult = SoloRaidPeriodResult.Success;
        response.JoinData = GetJoinData(levelData);
    }

    public static void GetLevelInfo(User user, ref ResGetLevelSoloRaid response, int raidLevel)
    {
        int raidId = GetRaidId();

        response.PeriodResult = SoloRaidPeriodResult.Success;
        var raidData = GetSoloRaidData(user, raidId, isAdd: false);
        var levelData = GetSoloRaidLevelData(raidData, raidLevel, SoloRaidType.Normal, true);
        if (levelData is null) return;

        response.Raid = new NetNormalSoloRaid
        {
            Level = raidLevel,
            Hp = levelData.Hp - levelData.TotalDamage,
        };
        response.RaidJoinCount = levelData.RaidJoinCount;
        response.JoinData = GetJoinData(levelData);
    }

    public static void GetLevelPracticeInfo(User user, ref ResGetLevelPracticeSoloRaid response, int raidLevel)
    {
        int raidId = GetRaidId();

        response.PeriodResult = SoloRaidPeriodResult.Success;
        var raidData = GetSoloRaidData(user, raidId, isAdd: false);
        var levelData = GetSoloRaidLevelData(raidData, raidLevel, SoloRaidType.Practice, true);
        if (levelData is null) return;

        response.Raid = new NetPracticeSoloRaid
        {
            Level = raidLevel,
            Hp = levelData.Hp - levelData.TotalDamage,
        };
        response.RaidJoinCount = levelData.RaidJoinCount;
        response.PeriodResult = SoloRaidPeriodResult.Success;
        response.JoinData = GetJoinData(levelData);
    }

    public static void GetLevelTrialInfo(User user, ref ResGetLevelTrialSoloRaid response, int raidLevel)
    {
        int raidId = GetRaidId();

        response.PeriodResult = SoloRaidPeriodResult.Success;
        var raidData = GetSoloRaidData(user, raidId, isAdd: false);
        var levelData = GetSoloRaidLevelData(raidData, raidLevel, SoloRaidType.Trial, true);
        if (levelData is null) return;

        response.Raid = new NetTrialSoloRaid
        {
            Level = raidLevel,
            Damage = levelData.TotalDamage,
        };
        response.RaidJoinCount = levelData.RaidJoinCount;
        response.PeriodResult = SoloRaidPeriodResult.Success;
        response.JoinData = GetJoinData(levelData);
    }

    public static void GetSoloRaidLog(User user, ref ResGetSoloRaidLogs response, int raidId, int raidLevel)
    {
        // ResGetSoloRaidLogs Fields:
        //  RepeatedField<NetSoloRaidLog> Logs
        //  SoloRaidBanResult BanResult
        //  RepeatedField<NetSoloRaidLog> PracticeLogs
        // NetSoloRaidLog Fields:
        //  long Damage
        //  RepeatedField<NetSoloRaidTeamCharacter> Team
        //  bool Kill
        // NetSoloRaidTeamCharacter Fields:
        //  int Slot
        //  int Tid
        //  int Lv
        //  int Combat
        //  int CostumeId

        if (raidId == 0) raidId = GetRaidId();
        var raidData = GetSoloRaidData(user, raidId);
        var levelData = GetSoloRaidLevelData(raidData, raidLevel, SoloRaidType.Normal);
        if (levelData is not null && levelData.Logs.Count > 0)
        {
            response.Logs.AddRange(levelData.Logs.Select(x => x.ToNet()));
        }
        levelData = GetSoloRaidLevelData(raidData, raidLevel, SoloRaidType.Normal, true);
        if (levelData is not null && levelData.Logs.Count > 0)
        {
            response.Logs.AddRange(levelData.Logs.Select(x => x.ToNet()));
        }

        var practiceLevelData = GetSoloRaidLevelData(raidData, raidLevel, type: SoloRaidType.Practice);
        if (practiceLevelData is not null && practiceLevelData.Logs.Count > 0)
        {
            response.PracticeLogs.AddRange(practiceLevelData.Logs.Select(x => x.ToNet()));
        }
        practiceLevelData = GetSoloRaidLevelData(raidData, raidLevel, type: SoloRaidType.Practice, true);
        if (practiceLevelData is not null && practiceLevelData.Logs.Count > 0)
        {
            response.PracticeLogs.AddRange(practiceLevelData.Logs.Select(x => x.ToNet()));
        }
    }

    public static void GetSoloRaidRanking(User user, ref ResGetSoloRaidRanking response, bool includeLeaderboard = true)
    {
        int raidId = GetRaidId();
        using var context = GameContext.CreateNew();
        var accounts = context.Users.Select(account => account.ID).ToHashSet();
        var scores = new List<(User Player, long Damage)>();
        foreach (var player in JsonDb.Instance.Users.ToArray())
        {
            if (!accounts.Contains(player.ID))
                continue;

            lock (player)
            {
                if (!player.SoloRaidData.TryGetValue(raidId, out var raid))
                    continue;

                long best = raid.SoloRaidLevels
                    .Where(level => level.Type == SoloRaidType.Trial && level.IsClear && !level.IsOpen)
                    .Select(level => level.TotalDamage).DefaultIfEmpty().Max();
                if (best > 0)
                    scores.Add((player, best));
            }
        }

        var ordered = scores.OrderByDescending(score => score.Damage).ThenBy(score => score.Player.ID).ToList();
        response.TotalUserCount = ordered.Count;
        if (includeLeaderboard)
            response.Rankings.AddRange(ordered.Take(100).Select((score, index) => CreateEntry(score.Player, score.Damage, index + 1)));
        int ownIndex = ordered.FindIndex(score => score.Player.ID == user.ID);
        response.User = CreateEntry(user, ownIndex < 0 ? 0 : ordered[ownIndex].Damage, ownIndex + 1);

        static NetSoloRaidRankingData CreateEntry(User player, long damage, int rank) => new()
        {
            Ranking = rank,
            Damage = damage,
            User = LobbyHandler.CreateWholeUserDataFromDbUser(player)
        };
    }

    public static void FastBattle(User user, ref ResFastBattleSoloRaid response, int raidId, int raidLevel, int clearCount)
    {
        if (raidId == 0) raidId = GetRaidId();
        response.PeriodResult = SoloRaidPeriodResult.Failure;
        if (!IsOpen || raidId != GetRaidId() || clearCount <= 0)
            return;

        var raid = GetSoloRaidData(user, raidId);
        var preset = GetPreset(raidId, raidLevel);
        if (raid == null || clearCount > DailyLimit - raid.RaidOpenCount ||
            preset == null || preset.QuickBattleType == QuickBattleType.None ||
            GetSoloRaidLevelData(raid, raidLevel, SoloRaidType.Normal)?.IsClear != true ||
            GameData.Instance.GetRewardTableEntry(preset.RewardId) is not { } rewardRecord)
            return;

        NetRewardData reward = new();
        for (int i = 0; i < clearCount; i++)
            reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, rewardRecord));

        raid.RaidOpenCount += clearCount;
        response.Reward = reward;
        response.RaidOpenCount = raid.RaidOpenCount;
        response.PeriodResult = SoloRaidPeriodResult.Success;
        JsonDb.Save();
    }

    private static (int RewardId, int FirstRewardId, SoloRaidLevelData? Level)
        SetDamage(User user, int raidLevel, int team, long damage, int waveId,
            RepeatedField<NetAntiCheatCharacter> characters, SoloRaidType type, int battleResult)
    {
        int raidId = GetRaidId();
        var raid = GetSoloRaidData(user, raidId);
        var level = GetSoloRaidLevelData(raid, raidLevel, type, isOpen: true);
        var preset = GetPreset(raidId, raidLevel);
        if (raid == null || level == null || level.RaidJoinCount >= MaxTeams || preset == null ||
            preset.Wave != waveId || damage < 0 ||
            (type != SoloRaidType.Practice && (level.PendingTeam != team || level.UsedTeams.Contains(team))) ||
            characters.Any(character => character.CharacterSpec == null))
            return (0, 0, null);

        level.PendingTeam = null;
        if (battleResult is 4 or 6)
            return (0, 0, level);

        var oldLevel = GetSoloRaidLevelData(raid, raidLevel, type);
        bool damageScoreMode = type == SoloRaidType.Trial || (type == SoloRaidType.Practice && raidLevel == 8);
        long remaining = (damageScoreMode ? long.MaxValue : level.Hp) - level.TotalDamage;
        long acceptedDamage = Math.Min(damage, Math.Max(0, remaining));
        level.TotalDamage += acceptedDamage;
        level.RaidJoinCount++;
        if (type != SoloRaidType.Practice)
            level.UsedTeams.Add(team);

        bool killed = !damageScoreMode && level.TotalDamage >= level.Hp;
        bool finished = killed || level.RaidJoinCount >= MaxTeams;
        level.Status = killed || (finished && damageScoreMode) ? SoloRaidStatus.Kill : SoloRaidStatus.Alive;

        var logData = new SoloRaidLogData { Damage = acceptedDamage, Kill = killed };
        foreach (var character in characters)
        {
            logData.Team.Add(new TeamCharacterData
            {
                Slot = character.Slot,
                Tid = character.Tid,
                Csn = character.Csn,
                Lv = character.CharacterSpec.Level,
                Combat = (int)character.CharacterSpec.Combat,
                CostumeId = user.Characters.FirstOrDefault(owned => owned.Csn == character.Csn)?.CostumeId ?? 0
            });
        }
        level.Logs.Add(logData);

        if (finished)
        {
            level.IsOpen = false;
            level.IsClear = killed || damageScoreMode;
            if (!level.IsClear || (type == SoloRaidType.Trial && oldLevel != null && oldLevel.TotalDamage >= level.TotalDamage))
                raid.SoloRaidLevels.Remove(level);
            else if (oldLevel != null)
                raid.SoloRaidLevels.Remove(oldLevel);
        }

        return killed && type == SoloRaidType.Normal
            ? (preset.RewardId, oldLevel?.IsClear == true ? 0 : preset.FirstClearRewardId, level)
            : (0, 0, level);
    }

    public static NetSoloRaidJoinData GetJoinData(SoloRaidLevelData? levelData)
    {
        var joinData = new NetSoloRaidJoinData();
        if (levelData is null || levelData.Logs.Count <= 0) return joinData;
        foreach (var item in levelData.Logs)
        {
            joinData.CsnList.AddRange(item.Team.Select(l => l.Csn));
        }

        return joinData;
    }

    /// <summary>
    /// Gets the solo raid data for the user
    /// </summary>
    public static SoloRaidInfo? GetSoloRaidData(User user, int raidId, bool isAdd = false)
    {
        // Get the solo raid data for the raidId, if not found, isAdd is true, create a new one
        if (!user.SoloRaidData.TryGetValue(raidId, out var raidData))
        {
            raidData = new() { RaidId = raidId, LastDateDay = user.GetDateDay() };
            if (isAdd) user.SoloRaidData.TryAdd(raidId, raidData);
            return isAdd ? raidData : null;
        }

        ResetOpenCount(user, ref raidData);
        return raidData;
    }

    /// <summary>
    /// Gets the last clear level id 
    /// </summary>
    public static int GetLastClearLevelId(User user, int raidId)
    {
        var raidData = GetSoloRaidData(user, raidId, isAdd: false);
        if (raidData is null || !raidData.SoloRaidLevels.Where(r => r.IsClear && r.Type == SoloRaidType.Normal).Any()) return 0;
        return raidData.SoloRaidLevels.Where(r => r.IsClear && r.Type == SoloRaidType.Normal).Max(r => r.RaidLevel);
    }

    public static SoloRaidLevelData? GetSoloRaidLevelData(SoloRaidInfo? raidData, int raidLevel, SoloRaidType type, bool isOpen = false)
    {
        return raidData?.SoloRaidLevels.FirstOrDefault(r => r.RaidLevel == raidLevel && r.Type == type && r.IsOpen == isOpen);
    }

    public static void ResetOpenCount(User user, ref SoloRaidInfo? raidData)
    {
        if (raidData is null) return;
        int newDateDay = user.GetDateDay();
        if (newDateDay <= raidData.LastDateDay) return;
        Logging.WriteLine($"Reset OpenCount: LastDateDay: {raidData.LastDateDay}, NewDateDay: {newDateDay}, Old: {raidData.RaidOpenCount}, New: 0 ", LogType.Warning);
        raidData.LastDateDay = newDateDay;
        raidData.RaidOpenCount = 0;
        raidData.TrialCount = 0;
    }

    /// <summary>
    /// Gets the solo raid period data
    /// </summary>
    /// <returns></returns>
    public static NetSoloRaidPeriodData GetSoloRaidPeriod()
    {
        // Closed from GM Tools: every date is in the past, as after a season ends.
        DateTime utcNow = DateTime.UtcNow.Date.AddDays(IsOpen ? 0 : -30);
        return new NetSoloRaidPeriodData
        {
            VisibleDate = utcNow.AddDays(-10).Ticks,
            StartDate = utcNow.AddDays(-5).Ticks,
            EndDate = utcNow.AddDays(5).Ticks,
            DisableDate = utcNow.AddDays(10).Ticks,
            SettleDate = utcNow.AddDays(15).Ticks,
        };
    }

    private static int GetStatEnhanceIdByWave(int wave)
    {
        // Get the intercept data for the wave, if not found, return 0
        if (!GameData.Instance.WaveIntercept001Table.TryGetValue(wave, out var intercept)) return 0;
        log.Debug($"Fond WaveIntercept001: Wave: {wave}, WaveIntercept: {JsonConvert.SerializeObject(intercept)}");
        if (intercept.TargetList!.Count == 0) return 0;

        var monsterId = intercept.TargetList[0]; // monsterId is the first element of the TargetList
        // Get the monster data for the monsterId, if not found, return 0
        if (!GameData.Instance.MonsterTable.TryGetValue(monsterId, out var monster)) return 0;
        monster.SkillData = [];
        log.Debug($"Fond Monster: MonsterId: {monsterId}, Monster: {JsonConvert.SerializeObject(monster)}");
        return monster.StatenhanceId;
    }

    /// <summary>
    /// The season being played: the one chosen in GM Tools, or the newest one.
    /// </summary>
    public static int GetRaidId()
    {
        int chosen = JsonDb.Instance?.SoloRaidId ?? 0;
        return GameData.Instance.SoloRaidManagerTable.ContainsKey(chosen)
            ? chosen
            : GameData.Instance.SoloRaidManagerTable.Keys.Max();
    }

    public static bool IsOpen => !(JsonDb.Instance?.SoloRaidClosed ?? false);

    /// <summary>
    /// The seasons that have battles, newest first, with their hardest wave (used to name the boss).
    /// </summary>
    public static IEnumerable<(SoloRaidManagerRecord Raid, SoloRaidPresetRecord Preset)> GetSeasons()
    {
        var presets = GameData.Instance.SoloRaidPresetTable.Values.ToLookup(preset => preset.PresetGroupId);
        return GameData.Instance.SoloRaidManagerTable.Values
            .Where(raid => presets.Contains(raid.MonsterPreset))
            .OrderByDescending(raid => raid.Id)
            .Select(raid => (raid, presets[raid.MonsterPreset].MaxBy(preset => preset.WaveOrder)!));
    }
}
