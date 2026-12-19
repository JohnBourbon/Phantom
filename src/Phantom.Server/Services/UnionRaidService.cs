using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;

namespace Phantom.Server.Services;

/// <summary>Union Raid progress of one union for the current season.</summary>
public class UnionRaidGuildState
{
    public int ManagerId { get; set; }
    public long SeasonStartTicks { get; set; }
    // Normal: the boss being fought (level = lap 1..10, step = boss 1..5) and its remaining HP.
    public int Level { get; set; } = 1;
    public int Step { get; set; } = 1;
    public long LeftHp { get; set; } = -1;
    public bool NormalCleared { get; set; }
    public int NormalClearDay { get; set; }
    // Hard: one entry per boss.
    public Dictionary<int, UnionRaidHardBoss> Hard { get; set; } = [];
    public long TotalDamage { get; set; }
    public List<UnionRaidLog> Logs { get; set; } = [];
    public bool Settled { get; set; }
}

public class UnionRaidHardBoss
{
    public int Level { get; set; } = 1;
    public long LeftHp { get; set; } = -1;
    public long TrialDamage { get; set; }
}

public class UnionRaidLog
{
    public long Usn { get; set; }
    public string Nickname { get; set; } = "";
    public int Level { get; set; }
    public int Step { get; set; }
    public long Damage { get; set; }
    public long LeftHp { get; set; }
    public bool Kill { get; set; }
    public long DamageAtTicks { get; set; }
    public int Day { get; set; }
    public int Difficulty { get; set; }
    public bool Practice { get; set; }
    public List<int[]> Team { get; set; } = []; // slot, tid, level, combat, costume
}

internal static class UnionRaidService
{
    public const int Bosses = 5;
    public const int NormalLevels = 10;
    public const int HardLevels = 3;
    public const int DailyEntries = 3;
    private const int SeasonDays = 7;
    private static readonly object Gate = new();

    public static int ManagerId => GameData.Instance.UnionRaidManagerTable.Count == 0 ? 0
        : GameData.Instance.UnionRaidManagerTable.Keys.Max();

    /// <summary>The season always runs: it starts on the latest weekly reset and lasts a week.</summary>
    public static (DateTime Start, DateTime End) Season()
    {
        var reset = JsonDb.Instance.ResetHourUtcTime;
        var now = DateTime.UtcNow;
        var day = now.AddHours(-reset).Date;
        int sinceMonday = ((int)day.DayOfWeek + 6) % 7;
        var start = day.AddDays(-sinceMonday).AddHours(reset);
        return (start, start.AddDays(SeasonDays).AddMinutes(-30));
    }

    public static int SeasonDay() => Math.Clamp((int)(DateTime.UtcNow - Season().Start).TotalDays + 1, 1, SeasonDays);

    public static NetUnionRaidPeriodData Period()
    {
        var (start, end) = Season();
        return new NetUnionRaidPeriodData
        {
            VisibleDate = start.AddDays(-1).Ticks,
            StartDate = start.Ticks,
            EndDate = end.Ticks,
            SettleDate = end.AddMinutes(10).Ticks,
            DisableDate = start.AddDays(SeasonDays).Ticks,
        };
    }

    public static int DefaultTierId => GameData.Instance.UnionRaidRankingTierTable.Values
        .OrderByDescending(t => t.Priority).Select(t => t.Id).FirstOrDefault();

    /// <summary>The player's in-game name, kept with the account rather than the save.</summary>
    public static string NameOf(User user)
    {
        if (!string.IsNullOrEmpty(user.Nickname)) return user.Nickname;
        using var db = GameContext.CreateNew();
        return db.Users.Find(user.ID)?.Nickname ?? "";
    }

    public static GuildDetails? GuildOf(User user) => GuildService.FindMembership(user.ID);

    /// <summary>Runs an action on the union's raid state, creating or renewing it for the season.</summary>
    public static T WithState<T>(GuildDetails guild, Func<UnionRaidGuildState, T> action)
    {
        lock (Gate)
        {
            int number = (int)guild.Number;
            var seasonStart = Season().Start.Ticks;
            SettleFinishedSeasons(seasonStart);
            if (!JsonDb.Instance.UnionRaids.TryGetValue(number, out var state) ||
                state.ManagerId != ManagerId || state.SeasonStartTicks != seasonStart)
            {
                state = new UnionRaidGuildState { ManagerId = ManagerId, SeasonStartTicks = seasonStart };
                JsonDb.Instance.UnionRaids[number] = state;
            }
            if (state.LeftHp < 0) state.LeftHp = BossHp(UnionRaidDifficultyType.Normal, state.Step, state.Level);
            // Logs saved before names were read from the account have none; fill them in once.
            foreach (var log in state.Logs.Where(l => string.IsNullOrEmpty(l.Nickname)))
                if (JsonDb.GetUser((ulong)log.Usn) is { } owner) log.Nickname = NameOf(owner);
            var result = action(state);
            JsonDb.Save();
            return result;
        }
    }

    private static void SettleFinishedSeasons(long seasonStart)
    {
        var finished = JsonDb.Instance.UnionRaids
            .Where(kv => kv.Value.SeasonStartTicks != seasonStart && !kv.Value.Settled)
            .ToDictionary(kv => kv.Key, kv => kv.Value);
        if (finished.Count == 0) return;
        foreach (var state in finished.Values) state.Settled = true;
        UnionRaidSettlement.Settle(finished);
        foreach (var number in finished.Keys) JsonDb.Instance.UnionRaids.Remove(number);
        JsonDb.Save();
    }

    public static UnionRaidPresetRecord? Preset(UnionRaidDifficultyType difficulty, int step, int level, bool trial = false,
        int managerId = 0)
    {
        var manager = GameData.Instance.UnionRaidManagerTable.GetValueOrDefault(managerId == 0 ? ManagerId : managerId);
        if (manager is null) return null;
        return GameData.Instance.UnionRaidPresetTable.Values.FirstOrDefault(p =>
            p.PresetGroupId == manager.MonsterPreset && p.DifficultyType == difficulty &&
            p.WaveOrder == step && p.WaveChangeStep == level && p.IsTrial == trial);
    }

    /// <summary>
    /// Stores the HP the client computed for a boss. A boss nobody has hit yet takes the new value at once,
    /// and a boss already hit keeps the damage dealt so far.
    /// </summary>
    public static void LearnBossHp(UnionRaidGuildState state, UnionRaidDifficultyType difficulty, int step, int level, long hp)
    {
        if (hp <= 0) return;
        var preset = Preset(difficulty, step, level);
        if (preset is null) return;
        long previous = BossHp(difficulty, step, level);
        JsonDb.Instance.UnionRaidBossHp[preset.Id] = hp;
        if (previous == hp) return;
        Utils.Logging.WriteLine($"[UnionRaid] boss HP for preset {preset.Id} set to {hp} (was {previous})", Utils.LogType.Info);
        if (difficulty == UnionRaidDifficultyType.Normal && !state.NormalCleared && state.Step == step && state.Level == level)
            state.LeftHp = Math.Max(1, hp - (previous - state.LeftHp));
        if (difficulty == UnionRaidDifficultyType.Hard && state.Hard.TryGetValue(step, out var boss) && boss.Level == level)
            boss.LeftHp = Math.Max(1, hp - (previous - boss.LeftHp));
    }

    public static bool HasTrial(int step) => Preset(UnionRaidDifficultyType.Hard, step, HardLevels + 1, true) is not null;

    public static long BossHp(UnionRaidDifficultyType difficulty, int step, int level, bool trial = false)
    {
        var preset = Preset(difficulty, step, level, trial);
        if (preset is null) return 0;
        // The client reports the HP it computes for each boss when practicing; prefer that value.
        if (JsonDb.Instance.UnionRaidBossHp.TryGetValue(preset.Id, out var reported) && reported > 0) return reported;
        var data = GameData.Instance;
        WaveDataRecord? wave = data.WaveIntercept001Table.GetValueOrDefault(preset.Wave);
        if (wave?.TargetList is not { Count: > 0 } targets) return 0;
        if (!data.MonsterTable.TryGetValue(targets[0], out var monster)) return 0;
        return data.MonsterStatEnhanceTable.Values
            .Where(m => m.GroupId == monster.StatenhanceId && m.Lv == preset.MonsterStageLv)
            .Sum(m => (long)m.LevelHp);
    }

    public static NetUnionRaidGuildInfo NormalInfo(GuildDetails guild, UnionRaidGuildState state) => new()
    {
        Gsn = guild.Number,
        AchieveLevel = state.Level,
        AchieveStep = state.Step,
        LeftHp = state.NormalCleared ? 0 : Math.Max(0, state.LeftHp),
    };

    public static UnionRaidHardBoss HardBoss(UnionRaidGuildState state, int step)
    {
        if (!state.Hard.TryGetValue(step, out var boss))
            state.Hard[step] = boss = new UnionRaidHardBoss();
        if (boss.LeftHp < 0 && boss.Level <= HardLevels)
            boss.LeftHp = BossHp(UnionRaidDifficultyType.Hard, step, boss.Level);
        return boss;
    }

    public static IEnumerable<NetUnionRaidGuildInfo> HardInfo(GuildDetails guild, UnionRaidGuildState state)
    {
        for (int step = 1; step <= Bosses; step++)
        {
            var boss = HardBoss(state, step);
            var info = new NetUnionRaidGuildInfo { Gsn = guild.Number, AchieveLevel = boss.Level, AchieveStep = step };
            if (boss.Level > HardLevels && HasTrial(step)) info.LastBossTotalDamage = boss.TrialDamage;
            else info.LeftHp = Math.Max(0, boss.LeftHp);
            yield return info;
        }
    }

    public static NetUnionRaidJoinData JoinData(User user)
    {
        user.ResetDataIfNeeded();
        var data = new NetUnionRaidJoinData
        {
            PlayCount = user.ResetableData.UnionRaidPlayCount,
            HardPlayCount = user.ResetableData.UnionRaidHardPlayCount,
        };
        data.CsnList.AddRange(user.ResetableData.UnionRaidUsedCsns);
        return data;
    }

    public static List<long> TeamCsns(User user, int team)
    {
        if (!user.UserTeams.TryGetValue((int)TeamType.UnionRaid, out var teams)) return [];
        var slots = teams.Teams.FirstOrDefault(t => t.TeamNumber == team)?.Slots;
        return slots?.Where(s => s.Value > 0).Select(s => s.Value).ToList() ?? [];
    }

    public static List<int[]> TeamLog(User user, List<long> csns) => csns
        .Select((csn, i) => (csn, slot: i + 1, ch: user.GetCharacterBySerialNumber(csn)))
        .Where(x => x.ch is not null)
        .Select(x => new[] { x.slot, x.ch!.Tid, user.GetCharacterLevel((int)x.csn, x.ch.Level),
            Phantom.Server.Utils.FormulaUtils.CalculateCP(user, x.csn), x.ch.CostumeId })
        .ToList();

    public static NetUnionRaidRankInfo RankInfo(GuildDetails guild)
    {
        lock (Gate)
        {
            var season = Season().Start.Ticks;
            var ranked = JsonDb.Instance.UnionRaids
                .Where(kv => kv.Value.SeasonStartTicks == season && kv.Value.ManagerId == ManagerId)
                .OrderByDescending(kv => kv.Value.TotalDamage).Select(kv => kv.Key).ToList();
            var mine = JsonDb.Instance.UnionRaids.GetValueOrDefault((int)guild.Number);
            int rank = ranked.IndexOf((int)guild.Number);
            return new NetUnionRaidRankInfo
            {
                Ranking = rank < 0 ? 0 : rank + 1,
                TotalDamage = mine?.SeasonStartTicks == season ? mine.TotalDamage : 0,
                NormalClearDay = mine?.SeasonStartTicks == season ? mine.NormalClearDay : 0,
            };
        }
    }

    public static List<(int Number, UnionRaidGuildState State)> Ranked()
    {
        lock (Gate)
        {
            var season = Season().Start.Ticks;
            return JsonDb.Instance.UnionRaids
                .Where(kv => kv.Value.SeasonStartTicks == season && kv.Value.ManagerId == ManagerId && kv.Value.TotalDamage > 0)
                .OrderByDescending(kv => kv.Value.TotalDamage)
                .Select(kv => (kv.Key, kv.Value)).ToList();
        }
    }

    public static NetUnionRaidData RaidData(User user)
    {
        var guild = GuildOf(user);
        var data = new NetUnionRaidData
        {
            UnionRaidState = guild is null || ManagerId == 0 ? UnionRaidState.Disable : UnionRaidState.Open,
            UnionRaidManagerTid = ManagerId,
            PeriodData = Period(),
            UnionRaidJoinData = JoinData(user),
            CurrentStatus = new() { LeftHp = 0 },
            UnionRaidRanking = new(),
        };
        if (guild is null || ManagerId == 0) return data;
        WithState(guild, state =>
        {
            data.CurrentStatus = NormalInfo(guild, state);
            data.NormalClearDay = state.NormalClearDay;
            data.HardInfo.AddRange(HardInfo(guild, state));
            return 0;
        });
        data.UnionRaidRanking = RankInfo(guild);
        data.TotalRank = Ranked().Count;
        return data;
    }

    public static NetUnionRaidTeamCharacter[] Team(UnionRaidLog log) => log.Team
        .Select(t => new NetUnionRaidTeamCharacter { Slot = t[0], Tid = t[1], Lv = t[2], Combat = t[3], CostumeId = t[4] })
        .ToArray();
}

internal static class UnionRaidSettlement
{
    private const int MailDays = 30;
    private static readonly Random Rng = new();

    /// <summary>Gives each union's season rewards by mail once the season is over.</summary>
    public static void Settle(Dictionary<int, UnionRaidGuildState> finished)
    {
        var ranked = finished.Where(kv => kv.Value.TotalDamage > 0)
            .OrderByDescending(kv => kv.Value.TotalDamage).Select(kv => kv.Key).ToList();
        foreach (var (number, state) in finished)
        {
            var guild = GuildService.FindByNumber(number);
            if (guild is null) continue;
            var participants = state.Logs.Where(l => !l.Practice).GroupBy(l => l.Usn)
                .ToDictionary(g => g.Key, g => g.Count());
            if (participants.Count == 0) continue;

            int rank = ranked.IndexOf(number) + 1;
            var tier = Tier(rank, ranked.Count, participants.Count);
            if (tier is not null) JsonDb.Instance.UnionRaidTiers[number] = tier.Id;

            // Every boss the union defeated in Normal gives its reward to the members who took part.
            var killRewards = state.Logs.Where(l => l.Kill && !l.Practice && l.Difficulty == (int)UnionRaidDifficultyType.Normal)
                .Select(l => UnionRaidService.Preset(UnionRaidDifficultyType.Normal, l.Step, l.Level, false, state.ManagerId)?.RewardId ?? 0)
                .Where(id => id > 0).ToList();

            foreach (var member in guild.Members)
            {
                if (!participants.TryGetValue((long)member.UserId, out int plays)) continue;
                var user = JsonDb.GetUser(member.UserId);
                if (user is null) continue;

                var rewards = new List<int>(killRewards);
                if (tier is not null && tier.RewardId > 0) rewards.Add(tier.RewardId);
                // One clear reward: the day Normal was fully cleared, or the "not cleared" one for everyone else.
                var clears = GameData.Instance.UnionRaidAllClearRewardTable.Values;
                var clear = state.NormalCleared
                    ? clears.Where(c => c.ConditionType == UnionRaidNormalConditionType.AllClear && c.ConditionValue >= state.NormalClearDay)
                        .OrderBy(c => c.ConditionValue).FirstOrDefault()
                    : null;
                clear ??= clears.FirstOrDefault(c => c.ConditionType == UnionRaidNormalConditionType.Join && plays >= c.ConditionValue);
                if (clear is not null && clear.RewardId > 0) rewards.Add(clear.RewardId);

                var attachments = Attachments(rewards);
                if (attachments.Count == 0) continue;
                Utils.AdminCommands.SendMail(user, 0, "Union Raid",
                    $"Season rewards. Union rank: {(rank > 0 ? rank : "-")}. Bosses defeated: {killRewards.Count}.",
                    MailDays, attachments);
            }
        }
    }

    private static UnionRaidRankingTierRecord? Tier(int rank, int unions, int participants)
    {
        if (rank <= 0) return null;
        foreach (var tier in GameData.Instance.UnionRaidRankingTierTable.Values.OrderBy(t => t.Priority))
        {
            bool match = tier.GrantType switch
            {
                GrantType.Rank => rank >= tier.GrantValueMin && rank <= tier.GrantValueMax,
                GrantType.RankPercent => Percent(rank, unions, tier.GrantValueMax) >= tier.GrantValueMin
                                         && Percent(rank, unions, tier.GrantValueMax) <= tier.GrantValueMax,
                GrantType.PlayCount => participants >= tier.GrantValueMin,
                _ => false,
            };
            if (match) return tier;
        }
        return null;
    }

    // Tables give percentages either as 0..100 or in hundredths (0..10000).
    private static double Percent(int rank, int total, int scaleHint) =>
        (scaleHint > 100 ? 10000d : 100d) * rank / Math.Max(1, total);

    private static List<MailAttachment> Attachments(IEnumerable<int> rewardIds)
    {
        var list = new List<MailAttachment>();
        foreach (var id in rewardIds)
        {
            if (!GameData.Instance.RewardDataRecords.TryGetValue(id, out var reward)) continue;
            foreach (var item in reward.Rewards)
            {
                if (item.RewardType == RewardType.None || item.RewardValue <= 0) continue;
                if (item.RewardPercent < 1000000 && Rng.Next(1000000) >= item.RewardPercent) continue;
                var same = list.FirstOrDefault(a => a.Type == (int)item.RewardType && a.Id == item.RewardId);
                if (same is not null) same.Count += item.RewardValue;
                else list.Add(new MailAttachment { Type = (int)item.RewardType, Id = item.RewardId, Count = item.RewardValue });
            }
        }
        return list;
    }
}
