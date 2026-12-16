using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/unionraid/getjoindata")]
public class GetUnionRaidJoinData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetUnionRaidJoinData>();
        await WriteDataAsync(new ResGetUnionRaidJoinData { UnionRaidJoinData = UnionRaidService.JoinData(GetUser()) });
    }
}

[GameRequest("/guild/unionraid/getstepinfo")]
public class GetUnionRaidStepInfo : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetUnionRaidStepInfo>();
        var guild = UnionRaidService.GuildOf(GetUser());
        var res = new ResGetUnionRaidStepInfo { Info = new() };
        if (guild is null) res.PeriodResult = UnionRaidPeriodResult.Failure;
        else UnionRaidService.WithState(guild, s =>
        {
            res.Info = UnionRaidService.NormalInfo(guild, s);
            res.NormalClearDay = s.NormalClearDay;
            return 0;
        });
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/hard/getstepinfo")]
public class GetUnionRaidHardStepInfo : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetUnionRaidHardStepInfo>();
        var guild = UnionRaidService.GuildOf(GetUser());
        var res = new ResGetUnionRaidHardStepInfo();
        if (guild is null) res.PeriodResult = UnionRaidPeriodResult.Failure;
        else UnionRaidService.WithState(guild, s => { res.Info.AddRange(UnionRaidService.HardInfo(guild, s)); return 0; });
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/get/nowplaying")]
public class GetUnionRaidNowPlaying : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetUnionRaidNowPlaying>();
        await WriteDataAsync(new ResGetUnionRaidNowPlaying { NowPlaying = false });
    }
}

[GameRequest("/guild/unionraid/hard/get/nowplaying")]
public class GetUnionRaidHardNowPlaying : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetUnionRaidHardNowPlaying>();
        await WriteDataAsync(new ResGetUnionRaidHardNowPlaying());
    }
}

[GameRequest("/guild/unionraid/enter")]
public class EnterUnionRaid : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqEnterUnionRaid>();
        var user = GetUser();
        var guild = UnionRaidService.GuildOf(user);
        var res = new ResEnterUnionRaid { Info = new(), BanPeriod = new() };
        if (guild is null)
        {
            res.PeriodResult = UnionRaidPeriodResult.Failure;
            await WriteDataAsync(res);
            return;
        }
        UnionRaidService.WithState(guild, s =>
        {
            res.Info = UnionRaidService.NormalInfo(guild, s);
            res.NormalClearDay = s.NormalClearDay;
            if (s.NormalCleared || req.RaidLevel != s.Level || req.RaidStep != s.Step)
                res.JoinResult = UnionRaidJoinResult.FailureAlreadyKilled;
            return 0;
        });
        res.JoinData = UnionRaidService.JoinData(user);
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/setdamage")]
public class SetUnionRaidDamage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetUnionRaidDamage>();
        var user = GetUser();
        var guild = UnionRaidService.GuildOf(user);
        var res = new ResSetUnionRaidDamage { Info = new(), BanPeriod = new() };
        if (guild is null)
        {
            res.PeriodResult = UnionRaidPeriodResult.Failure;
            await WriteDataAsync(res);
            return;
        }

        var csns = UnionRaidService.TeamCsns(user, req.Team);
        UnionRaidService.WithState(guild, s =>
        {
            if (s.NormalCleared || req.RaidLevel != s.Level || req.RaidStep != s.Step)
            {
                res.Status = StepStatus.AlreadyKilled;
                res.Info = UnionRaidService.NormalInfo(guild, s);
                res.NormalClearDay = s.NormalClearDay;
                return 0;
            }

            long damage = Math.Clamp(req.Damage, 0, Math.Max(0, s.LeftHp));
            s.LeftHp -= damage;
            s.TotalDamage += damage;
            bool kill = s.LeftHp <= 0;
            s.Logs.Add(new UnionRaidLog
            {
                Usn = (long)user.ID, Nickname = UnionRaidService.NameOf(user), Level = s.Level, Step = s.Step,
                Damage = damage, LeftHp = Math.Max(0, s.LeftHp), Kill = kill, DamageAtTicks = DateTime.UtcNow.Ticks,
                Day = UnionRaidService.SeasonDay(), Difficulty = (int)UnionRaidDifficultyType.Normal,
                Team = UnionRaidService.TeamLog(user, csns),
            });
            res.Status = kill ? StepStatus.Kill : StepStatus.Alive;
            if (kill)
            {
                if (s.Step < UnionRaidService.Bosses) s.Step++;
                else if (s.Level < UnionRaidService.NormalLevels) { s.Level++; s.Step = 1; }
                else { s.NormalCleared = true; s.NormalClearDay = UnionRaidService.SeasonDay(); }
                if (!s.NormalCleared) s.LeftHp = UnionRaidService.BossHp(UnionRaidDifficultyType.Normal, s.Step, s.Level);
            }
            res.Info = UnionRaidService.NormalInfo(guild, s);
            res.NormalClearDay = s.NormalClearDay;
            return 0;
        });

        lock (user)
        {
            user.ResetDataIfNeeded();
            user.ResetableData.UnionRaidPlayCount++;
            user.ResetableData.UnionRaidUsedCsns.AddRange(csns.Where(c => !user.ResetableData.UnionRaidUsedCsns.Contains(c)));
        }
        JsonDb.Save();
        res.JoinData = UnionRaidService.JoinData(user);
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/hard/enter")]
public class EnterUnionRaidHard : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqEnterUnionRaidHard>();
        var user = GetUser();
        var guild = UnionRaidService.GuildOf(user);
        var res = new ResEnterUnionRaidHard { BanPeriod = new() };
        if (guild is null)
        {
            res.PeriodResult = UnionRaidPeriodResult.Failure;
            await WriteDataAsync(res);
            return;
        }
        UnionRaidService.WithState(guild, s =>
        {
            var boss = UnionRaidService.HardBoss(s, req.RaidStep);
            bool trial = boss.Level > UnionRaidService.HardLevels;
            if (req.RaidLevel != boss.Level || (trial && !UnionRaidService.HasTrial(req.RaidStep)))
                res.JoinResult = UnionRaidJoinResult.FailureAlreadyKilled;
            res.HardInfo.AddRange(UnionRaidService.HardInfo(guild, s));
            return 0;
        });
        res.JoinData = UnionRaidService.JoinData(user);
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/hard/setdamage")]
public class SetUnionRaidHardDamage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetUnionRaidHardDamage>();
        var user = GetUser();
        var guild = UnionRaidService.GuildOf(user);
        var res = new ResSetUnionRaidHardDamage { BanPeriod = new() };
        if (guild is null)
        {
            res.PeriodResult = UnionRaidPeriodResult.Failure;
            await WriteDataAsync(res);
            return;
        }

        var csns = UnionRaidService.TeamCsns(user, req.Team);
        UnionRaidService.WithState(guild, s =>
        {
            var boss = UnionRaidService.HardBoss(s, req.RaidStep);
            bool trial = boss.Level > UnionRaidService.HardLevels;
            if (req.RaidLevel != boss.Level || (trial && !UnionRaidService.HasTrial(req.RaidStep)))
            {
                res.Status = StepStatus.AlreadyKilled;
                res.HardInfo.AddRange(UnionRaidService.HardInfo(guild, s));
                return 0;
            }

            long damage = Math.Max(0, req.Damage);
            bool kill = false;
            if (trial) boss.TrialDamage += damage;
            else
            {
                damage = Math.Min(damage, Math.Max(0, boss.LeftHp));
                boss.LeftHp -= damage;
                kill = boss.LeftHp <= 0;
                if (kill)
                {
                    boss.Level++;
                    boss.LeftHp = boss.Level <= UnionRaidService.HardLevels
                        ? UnionRaidService.BossHp(UnionRaidDifficultyType.Hard, req.RaidStep, boss.Level) : 0;
                }
            }
            s.TotalDamage += damage;
            s.Logs.Add(new UnionRaidLog
            {
                Usn = (long)user.ID, Nickname = UnionRaidService.NameOf(user), Level = req.RaidLevel, Step = req.RaidStep,
                Damage = damage, LeftHp = Math.Max(0, boss.LeftHp), Kill = kill, DamageAtTicks = DateTime.UtcNow.Ticks,
                Day = UnionRaidService.SeasonDay(), Difficulty = (int)UnionRaidDifficultyType.Hard,
                Team = UnionRaidService.TeamLog(user, csns),
            });
            res.Status = kill ? StepStatus.Kill : StepStatus.Alive;
            res.HardInfo.AddRange(UnionRaidService.HardInfo(guild, s));
            return 0;
        });

        lock (user)
        {
            user.ResetDataIfNeeded();
            user.ResetableData.UnionRaidHardPlayCount++;
        }
        JsonDb.Save();
        res.JoinData = UnionRaidService.JoinData(user);
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/practice/enter")]
public class EnterUnionRaidPractice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqEnterUnionRaidPractice>();
        await WriteDataAsync(new ResEnterUnionRaidPractice());
    }
}

[GameRequest("/guild/unionraid/hard/practice/enter")]
public class EnterUnionRaidHardPractice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqEnterUnionRaidHardPractice>();
        await WriteDataAsync(new ResEnterUnionRaidHardPractice());
    }
}

[GameRequest("/guild/unionraid/pratice/setdamage")]
public class SetUnionRaidPracticeDamage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetUnionRaidPracticeDamage>();
        UnionRaidPracticeLog.Add(GetUser(), req.RaidLevel, req.RaidStep, req.Damage, req.Team, UnionRaidDifficultyType.Normal, req.InitialHp);
        await WriteDataAsync(new ResSetUnionRaidPracticeDamage());
    }
}

[GameRequest("/guild/unionraid/pratice/setdamage/hard")]
public class SetUnionRaidHardPracticeDamage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetUnionRaidHardPracticeDamage>();
        UnionRaidPracticeLog.Add(GetUser(), req.RaidLevel, req.RaidStep, req.Damage, req.Team, UnionRaidDifficultyType.Hard, req.InitialHp);
        await WriteDataAsync(new ResSetUnionRaidHardPracticeDamage());
    }
}

internal static class UnionRaidPracticeLog
{
    public static void Add(User user, int level, int step, long damage, int team, UnionRaidDifficultyType difficulty, long initialHp)
    {
        var guild = UnionRaidService.GuildOf(user);
        if (guild is null) return;
        var csns = UnionRaidService.TeamCsns(user, team);
        UnionRaidService.WithState(guild, s =>
        {
            UnionRaidService.LearnBossHp(s, difficulty, step, level, initialHp);
            s.Logs.Add(new UnionRaidLog
            {
                Usn = (long)user.ID, Nickname = UnionRaidService.NameOf(user), Level = level, Step = step,
                Damage = Math.Max(0, damage), DamageAtTicks = DateTime.UtcNow.Ticks, Practice = true,
                Day = UnionRaidService.SeasonDay(), Difficulty = (int)difficulty,
                Team = UnionRaidService.TeamLog(user, csns),
            });
            return 0;
        });
    }
}

[GameRequest("/guild/unionraid/log/whole")]
public class GetUnionRaidWholeBattleLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetUnionRaidWholeBattleLog>();
        var guild = UnionRaidService.GuildOf(GetUser());
        var res = new ResGetUnionRaidWholeBattleLog();
        if (guild is not null) UnionRaidService.WithState(guild, s =>
        {
            res.Log.AddRange(s.Logs.Where(l => !l.Practice).OrderByDescending(l => l.DamageAtTicks).Select(l => new NetUnionRaidSimpleLog
            {
                Usn = l.Usn, Nickname = l.Nickname, RaidLevel = l.Level, Step = l.Step, Damage = l.Damage,
                Kill = l.Kill, DamageAt = l.DamageAtTicks, LeftHp = l.LeftHp, Day = l.Day - 1, Difficulty = l.Difficulty,
            }));
            return 0;
        });
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/log/user")]
public class GetUnionRaidUserBattleLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetUnionRaidUserBattleLog>();
        var user = GetUser();
        var guild = UnionRaidService.GuildOf(user);
        var res = new ResGetUnionRaidUserBattleLog();
        if (guild is not null) UnionRaidService.WithState(guild, s =>
        {
            foreach (var l in s.Logs.Where(l => l.Usn == (long)user.ID && (req.Step == 0 || l.Step == req.Step))
                         .OrderByDescending(l => l.DamageAtTicks))
                (l.Practice ? res.PracticeLog : res.Log).Add(UnionRaidLogs.Detail(l));
            return 0;
        });
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/log/step")]
public class GetUnionRaidStepBattleLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetUnionRaidStepBattleLog>();
        var guild = UnionRaidService.GuildOf(GetUser());
        var res = new ResGetUnionRaidStepBattleLog();
        if (guild is not null) UnionRaidService.WithState(guild, s =>
        {
            res.Log.AddRange(s.Logs.Where(l => !l.Practice && l.Step == req.Step)
                .OrderByDescending(l => l.Damage).Select(UnionRaidLogs.Detail));
            return 0;
        });
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/memberlog")]
public class GetUnionRaidMemberLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetUnionRaidMemberLog>();
        var guild = UnionRaidService.GuildOf(GetUser());
        var res = new ResGetUnionRaidMemberLog();
        if (guild is not null) UnionRaidService.WithState(guild, s =>
        {
            foreach (var l in s.Logs.Where(l => !l.Practice && (req.Usn == 0 || l.Usn == req.Usn)).OrderByDescending(l => l.DamageAtTicks))
            {
                var log = new NetUnionRaidMemberLog
                {
                    Usn = l.Usn, Nickname = l.Nickname, Level = l.Level, Step = l.Step, Damage = l.Damage,
                    DamageAt = l.DamageAtTicks, Kill = l.Kill, Day = l.Day - 1, Difficulty = l.Difficulty,
                };
                log.Team.AddRange(UnionRaidService.Team(l));
                res.Log.Add(log);
            }
            return 0;
        });
        await WriteDataAsync(res);
    }
}

internal static class UnionRaidLogs
{
    public static NetUnionRaidDetailLog Detail(UnionRaidLog l)
    {
        var log = new NetUnionRaidDetailLog
        {
            Usn = l.Usn, Nickname = l.Nickname, RaidLevel = l.Level, Damage = l.Damage,
            DamageAt = l.DamageAtTicks, Kill = l.Kill, Difficulty = l.Difficulty,
        };
        log.Team.AddRange(UnionRaidService.Team(l));
        return log;
    }
}

[GameRequest("/guild/unionraid/ranking/world")]
public class ListUnionRaidWorldRanking : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqListUnionRaidWorldRanking>();
        GetUser();
        var res = new ResListUnionRaidWorldRanking();
        int rank = 0;
        foreach (var (number, state) in UnionRaidService.Ranked().Take(100))
        {
            var guild = GuildService.FindByNumber(number);
            if (guild is null) continue;
            rank++;
            res.Rankings.Add(new NetUnionRaidRankingData
            {
                GuildData = GuildResponse.CreateSummary(guild),
                Tier = JsonDb.Instance.UnionRaidTiers.GetValueOrDefault(number, UnionRaidService.DefaultTierId),
                RankInfo = new() { Ranking = rank, TotalDamage = state.TotalDamage, NormalClearDay = state.NormalClearDay },
            });
        }
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/bosspopup/get")]
public class GetUnionRaidBossPopup : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetUnionRaidBossPopupData>();
        var user = GetUser();
        var res = new ResGetUnionRaidBossPopupData();
        if (user.UnionRaidBossPopups.TryGetValue(req.RaidId, out var popups))
            res.PopupData.AddRange(popups.Select(p => new NetUnionRaidBossPopupData { Level = p.Level, Step = p.Step, Difficulty = p.Difficulty }));
        await WriteDataAsync(res);
    }
}

[GameRequest("/guild/unionraid/bosspopup/set")]
public class SetUnionRaidBossPopup : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetUnionRaidBossPopupData>();
        var user = GetUser();
        user.UnionRaidBossPopups[req.RaidId] = req.PopupData
            .Select(p => new Models.UnionRaidPopupEntry { Level = p.Level, Step = p.Step, Difficulty = p.Difficulty }).ToList();
        JsonDb.Save();
        await WriteDataAsync(new ResSetUnionRaidBossPopupData());
    }
}
