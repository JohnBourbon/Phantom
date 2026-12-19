using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Services;
using Phantom.Server.Utils;
using Google.Protobuf.WellKnownTypes;

namespace Phantom.Server.LobbyServer.SoloraidMuseum;

internal static class SoloRaidMuseumHelper
{
    private const int MaxTeamCount = 5;

    public static SoloRaidMuseumStageData GetStage(User user, int stageId)
    {
        lock (user)
        {
            if (!user.SoloRaidMuseumData.TryGetValue(stageId, out var data))
            {
                data = new SoloRaidMuseumStageData { StageId = stageId };
                user.SoloRaidMuseumData[stageId] = data;
            }

            return data;
        }
    }

    public static ResGetSoloRaidMuseumData GetData(User user)
    {
        ResGetSoloRaidMuseumData response = new();
        var groups = GameData.Instance.MuseumGroupTable.Values.OrderBy(x => x.Order).ToList();
        foreach (var group in groups)
        {
            NetUserSoloRaidMuseumGroupInfo info = new() { GroupId = group.Id };
            foreach (var stage in GameData.Instance.MuseumStageTable.Values
                         .Where(x => x.GroupId == group.Id).OrderBy(x => x.Order))
            {
                var data = GetStage(user, stage.Id);
                RefreshNoLimitUnlock(data);
                info.StageModeList.Add(ToMode(data));
                info.ChallengeStageInfoList.Add(ToInfo(data, data.Challenge, false));
                info.NoLimitStageInfoList.Add(ToInfo(data, data.NoLimit, true));
            }
            response.GroupInfoList.Add(info);
        }

        var now = DateTime.UtcNow;
        var weekStart = now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7));
        response.WeeklyBuff = new NetSoloRaidMuseumWeeklyBuff
        {
            CurrentMuseumWeeklyBuffGroupTableId = GameData.Instance.MuseumWeeklyBuffGroupTable.Keys.DefaultIfEmpty().Max(),
            WeeklyBuffStartDate = Timestamp.FromDateTime(DateTime.SpecifyKind(weekStart, DateTimeKind.Utc)),
            WeeklyBuffEndDate = Timestamp.FromDateTime(DateTime.SpecifyKind(weekStart.AddDays(7), DateTimeKind.Utc)),
            WeeklyBuffSeasonEndDate = Timestamp.FromDateTime(DateTime.SpecifyKind(weekStart.AddDays(7), DateTimeKind.Utc)),
        };
        return response;
    }

    public static ResGetSoloRaidMuseumGroupData GetGroupData(User user, int groupId)
    {
        ResGetSoloRaidMuseumGroupData response = new();
        var stages = GameData.Instance.MuseumStageTable.Values
            .Where(x => x.GroupId == groupId).OrderBy(x => x.Order).ToList();
        var rankings = GetChallengeRankings(stages.Select(stage => stage.Id).ToHashSet());
        var guildNames = GuildService.MemberNames();
        foreach (var stage in stages)
        {
            var data = GetStage(user, stage.Id);
            RefreshNoLimitUnlock(data);
            var active = data.StageMode == SoloRaidMuseumStageMode.NoLimit ? data.NoLimit : data.Challenge;
            var teams = GetTeams(user, data).ToList();
            response.StageBattleDataList.Add(new NetSoloRaidMuseumStageBattleData
            {
                StageId = stage.Id,
                // The client also uses these values after a completed run to
                // open the result/battle flow.
                StageJoinCount = active.StageJoinCount,
                TotalDamage = active.TotalDamage,
                TotalStep = active.TotalStep,
                JoinData = active.IsInProgress ? JoinData(active) : new NetSoloRaidMuseumJoinData(),
                Teams = { teams },
            });
            // StageReadyPage requires the personal entry even for unranked players.
            var entries = rankings[stage.Id].OrderByDescending(entry => entry.Damage)
                .ThenBy(entry => entry.Player.ID).ToList();
            var ownIndex = entries.FindIndex(entry => entry.Player.ID == user.ID);
            var commonHp = GetCommonWaveHp(stage);
            var pastRanking = new NetSoloRaidMuseumStagePastRanking
            {
                StageId = stage.Id,
                UserRanking = new NetSoloRaidMuseumUserRankingData
                {
                    Ranking = ownIndex + 1,
                    Damage = ownIndex < 0 ? 0 : ToHallOfFameDamage(entries[ownIndex].Damage, commonHp),
                    CurrentUserData = CreateMuseumRankingProfile(user, guildNames),
                },
                TotalUserCount = entries.Count,
            };
            pastRanking.RankerRankingList.AddRange(entries.Take(50).Select((entry, index) =>
            {
                var profile = CreateMuseumRankingProfile(entry.Player, guildNames);
                return new NetSoloRaidMuseumRankerRankingData
                {
                    Ranking = index + 1,
                    Damage = ToHallOfFameDamage(entry.Damage, commonHp),
                    PastUserData = CreatePastUserData(profile),
                    CurrentUserData = profile,
                };
            }));
            AddMissingMissionRankReferences(stage, pastRanking, commonHp);
            response.PastRankingList.Add(pastRanking);
        }

        return response;
    }

    private static void AddMissingMissionRankReferences(MuseumStageRecord_Raw stage, NetSoloRaidMuseumStagePastRanking ranking, long commonHp)
    {
        // The mission screen looks up these exact ranks in the group response.
        // On a small leaderboard, supply only the missing damage references, without player data.
        var presentRanks = ranking.RankerRankingList.Select(entry => entry.Ranking).ToHashSet();
        var rankMissions = GameData.Instance.MuseumMissionTable.Values
            .Where(mission => mission.StageId == stage.Id &&
                mission.ModeType == MuseumStageModeType.Challenge &&
                mission.ConditionType == MuseumMissionConditionType.GetTotalDamageRanker)
            .OrderBy(mission => mission.ConditionValue);

        foreach (var mission in rankMissions)
        {
            if (!presentRanks.Add(mission.ConditionValue))
                continue;

            // The client subtracts the common waves' HP when displaying the mission target.
            ranking.RankerRankingList.Add(new NetSoloRaidMuseumRankerRankingData
            {
                Ranking = mission.ConditionValue,
                Damage = ToHallOfFameDamage(MissionTargetValue(mission), commonHp),
                // StageReadyPage also reads both profile messages when it renders this list.
                PastUserData = new NetPastWholeUserData(),
                CurrentUserData = new NetWholeUserData(),
            });
        }
    }

    public static ResGetSoloRaidMuseumMission GetMissions(User user, int stageId)
    {
        var stage = GetStage(user, stageId);
        ResGetSoloRaidMuseumMission response = new();
        var missions = GameData.Instance.MuseumMissionTable.Values
            .Where(x => x.StageId == stageId).OrderBy(x => x.Order).ToList();
        foreach (var mission in missions)
        {
            var mode = mission.ModeType == MuseumStageModeType.NoLimit ? stage.NoLimit : stage.Challenge;
            var received = mission.ModeType == MuseumStageModeType.NoLimit
                ? stage.ReceivedNoLimitMissions.Contains(mission.Id)
                : stage.ReceivedChallengeMissions.Contains(mission.Id);
            var net = new NetSoloRaidMuseumMissionData
            {
                MissionId = mission.Id,
                Progress = MissionProgress(mode, mission.ConditionType),
                IsReceived = received,
            };
            if (mission.ModeType == MuseumStageModeType.NoLimit)
                response.NoLimitMissionDataList.Add(net);
            else
                response.ChallengeMissionDataList.Add(net);
        }
        Logging.WriteLine($"[SoloRaidMuseum] mission stage={stageId}, challenge={response.ChallengeMissionDataList.Count}, noLimit={response.NoLimitMissionDataList.Count}", LogType.Debug);
        var points = GetRankingPoints(user, stageId);
        response.MuseumTotalRankingPoint = points.total;
        response.MuseumGroupRankingPoint = points.group;
        return response;
    }

    public static (int total, int group) GetRankingPoints(User user, int stageId)
    {
        var groupId = GameData.Instance.MuseumStageTable.TryGetValue(stageId, out var selectedStage)
            ? selectedStage.GroupId : 0;
        var total = 0;
        var group = 0;
        foreach (var stage in user.SoloRaidMuseumData.Values)
        {
            foreach (var missionId in stage.ReceivedChallengeMissions.Concat(stage.ReceivedNoLimitMissions))
            {
                if (!GameData.Instance.MuseumMissionTable.TryGetValue(missionId, out var mission)) continue;
                total += mission.RankingPointAmount;
                if (GameData.Instance.MuseumStageTable.TryGetValue(mission.StageId, out var missionStage) &&
                    missionStage.GroupId == groupId)
                    group += mission.RankingPointAmount;
            }
        }
        return (total, group);
    }

    public static NetUserSoloRaidMuseumStageMode SetMode(User user, int stageId, SoloRaidMuseumStageMode mode)
    {
        var stage = GetStage(user, stageId);
        if (mode == SoloRaidMuseumStageMode.NoLimit && !stage.IsNoLimitUnlocked)
            mode = SoloRaidMuseumStageMode.Challenge;
        stage.StageMode = mode;
        JsonDb.Save();
        return ToMode(stage);
    }

    public static SoloRaidMuseumModeData Open(User user, int stageId, bool noLimit, IEnumerable<int> teams)
    {
        RequireMode(stageId, noLimit);
        var stage = GetStage(user, stageId);
        var mode = noLimit ? stage.NoLimit : stage.Challenge;
        if (noLimit && !HasClearedChallenge(stageId, stage.Challenge.BestDamage))
            throw new BadHttpRequestException("Museum No Limit is locked", 400);

        var requestedTeams = teams.Distinct().ToHashSet();
        var savedLogs = mode.Logs.Where(log => requestedTeams.Contains(log.TeamNumber)).ToList();
        if (requestedTeams.Count >= MaxTeamCount || savedLogs.Count != requestedTeams.Count ||
            savedLogs.Select(log => log.TeamNumber).Distinct().Count() != requestedTeams.Count)
            throw new BadHttpRequestException("Invalid Museum teams to reuse", 400);

        mode.PendingBattle = null;
        mode.CurrentLogs = savedLogs
            .Select(x =>
            {
                var log = CloneLog(x);
                if (log.Team.Count == 0)
                    log.Team = CreateTeamSnapshot(user, stage, log.TeamNumber);
                log.Step = noLimit ? GetNoLimitStep(stageId, log.Damage) : 0;
                return log;
            })
            .ToList();
        UpdateRunTotals(mode);
        mode.IsInProgress = true;
        mode.OpenTeams = requestedTeams.ToList();
        JsonDb.Save();
        return mode;
    }

    public static void Enter(User user, int stageId, bool noLimit, int teamNumber)
    {
        RequireMode(stageId, noLimit);
        if (!user.SoloRaidMuseumData.TryGetValue(stageId, out var stage))
            throw new BadHttpRequestException("Open the Museum run before entering a battle", 400);

        var mode = noLimit ? stage.NoLimit : stage.Challenge;
        if (!mode.IsInProgress || mode.CurrentLogs.Count >= MaxTeamCount || teamNumber is < 1 or > MaxTeamCount ||
            (noLimit && !HasClearedChallenge(stageId, stage.Challenge.BestDamage)))
            throw new BadHttpRequestException("Museum team cannot enter this run", 400);

        var snapshot = CreateTeamSnapshot(user, stage, teamNumber);
        var usedCharacters = JoinData(mode).CsnList.ToHashSet();
        if (snapshot.Count == 0 || snapshot.Count > 5 ||
            snapshot.Select(member => member.Csn).Distinct().Count() != snapshot.Count ||
            snapshot.Any(member => usedCharacters.Contains(member.Csn) ||
                !user.Characters.Any(character => character.Csn == member.Csn)))
            throw new BadHttpRequestException("Invalid Museum team composition", 400);

        // Capture the roster before battle so edits to the preset cannot change the saved result.
        mode.PendingBattle = new SoloRaidMuseumLogData { TeamNumber = teamNumber, Team = snapshot };
        JsonDb.Save();
    }

    public static void Close(User user, int stageId, bool noLimit)
    {
        var stage = GetStage(user, stageId);
        var mode = noLimit ? stage.NoLimit : stage.Challenge;
        Logging.WriteLine($"[SoloRaidMuseum] close stage={stageId}, noLimit={noLimit}, joinCount={mode.StageJoinCount}, currentLogs={mode.CurrentLogs.Count}, totalDamage={mode.TotalDamage}", LogType.Info);
        mode.PendingBattle = null;
        mode.IsInProgress = false;
        JsonDb.Save();
    }

    public static (SoloRaidMuseumStageData stage, SoloRaidMuseumModeData mode) SetDamage(
        User user, int stageId, bool noLimit, NetSoloRaidMuseumBattleData? battle,
        NetAntiCheatBattleData? report, int battleResult)
    {
        var configuration = RequireMode(stageId, noLimit);
        var stage = user.SoloRaidMuseumData.GetValueOrDefault(stageId) ?? new SoloRaidMuseumStageData { StageId = stageId };
        var mode = noLimit ? stage.NoLimit : stage.Challenge;
        var pending = mode.PendingBattle;
        if (!mode.IsInProgress || pending is null || battle is null || battle.Team != pending.TeamNumber ||
            battle.Damage < 0 || mode.CurrentLogs.Count >= MaxTeamCount ||
            (noLimit && !HasClearedChallenge(stageId, stage.Challenge.BestDamage)))
        {
            Logging.WriteLine($"[SoloRaidMuseum] rejected battle outside an eligible entry stage={stageId}, noLimit={noLimit}, team={battle?.Team}", LogType.Warning);
            return (stage, mode);
        }

        // Retry and Maintenance do not consume a team. A subsequent Enter can start the battle again.
        if (battleResult is 4 or 6)
        {
            mode.PendingBattle = null;
            JsonDb.Save();
            return (stage, mode);
        }

        if (report is null || !IsMuseumWave(stageId, configuration, noLimit, report.WaveId) ||
            !pending.Team.Select(member => member.Csn).ToHashSet().SetEquals(report.Characters.Select(member => member.Csn)))
        {
            Logging.WriteLine($"[SoloRaidMuseum] rejected battle report stage={stageId}, noLimit={noLimit}, team={battle.Team}, wave={report?.WaveId}", LogType.Warning);
            return (stage, mode);
        }

        // The client still reports damage. The multiplier is an existing GM setting.
        var multiplier = double.IsFinite(stage.DebugDamageMultiplier) && stage.DebugDamageMultiplier >= 1
            ? Math.Min(stage.DebugDamageMultiplier, 1000)
            : 1;
        var scaledDamage = Math.Round(battle.Damage * multiplier, MidpointRounding.AwayFromZero);
        var damage = multiplier == 1 ? battle.Damage : scaledDamage >= long.MaxValue ? long.MaxValue : (long)scaledDamage;

        mode.PendingBattle = null;
        // The preset can be edited and reused with new characters. Give each saved fight
        // a distinct slot so its snapshot can be selected individually in a future Open.
        var usedLogSlots = mode.CurrentLogs.Select(log => log.TeamNumber).ToHashSet();
        if (usedLogSlots.Contains(pending.TeamNumber))
            pending.TeamNumber = Enumerable.Range(1, MaxTeamCount).First(slot => !usedLogSlots.Contains(slot));
        pending.Damage = damage;
        pending.Step = noLimit ? GetNoLimitStep(stageId, damage) : 0;
        mode.CurrentLogs.Add(pending);
        UpdateRunTotals(mode);

        if (mode.StageJoinCount >= MaxTeamCount)
        {
            mode.IsInProgress = false;
            // NoLimit records are ordered by total step first. Damage only breaks
            // ties, matching the result screen's best-step/best-damage comparison.
            var isNewRecord = noLimit
                ? mode.TotalStep > mode.BestStep ||
                  mode.TotalStep == mode.BestStep && mode.TotalDamage > mode.BestDamage
                : mode.TotalDamage > mode.BestDamage;
            if (isNewRecord)
            {
                if (noLimit)
                {
                    mode.BestStep = mode.TotalStep;
                    mode.BestDamage = mode.TotalDamage;
                }
                else
                {
                    mode.BestDamage = mode.TotalDamage;
                }
                mode.Logs = mode.CurrentLogs.Select(CloneLog).ToList();
            }

            if (!noLimit)
                stage.IsNoLimitUnlocked = HasClearedChallenge(stage.StageId, mode.BestDamage);
        }
        JsonDb.Save();
        return (stage, mode);
    }

    private static MuseumStageModeRecord_Raw RequireMode(int stageId, bool noLimit)
    {
        var mode = noLimit ? MuseumStageModeType.NoLimit : MuseumStageModeType.Challenge;
        var data = GameData.Instance;
        if (!data.MuseumStageTable.ContainsKey(stageId))
            throw new BadHttpRequestException("Unknown Museum stage", 400);

        return data.MuseumStageModeTable.Values.FirstOrDefault(record => record.StageId == stageId && record.ModeType == mode)
            ?? throw new BadHttpRequestException("Unknown Museum stage mode", 400);
    }

    private static bool IsMuseumWave(int stageId, MuseumStageModeRecord_Raw mode, bool noLimit, int wave)
    {
        if (wave <= 0)
            return false;
        if (wave == mode.Wave)
            return true;

        // Challenge passes through the original raid's waves before its final phase.
        var data = GameData.Instance;
        var stage = data.MuseumStageTable[stageId];
        return !noLimit && data.SoloRaidManagerTable.TryGetValue(stage.SoloRaidManagerId, out var raid) &&
            data.SoloRaidPresetTable.Values.Any(preset => preset.PresetGroupId == raid.MonsterPreset && preset.Wave == wave);
    }

    private static void UpdateRunTotals(SoloRaidMuseumModeData mode)
    {
        mode.StageJoinCount = mode.CurrentLogs.Count;
        mode.TotalDamage = mode.CurrentLogs.Aggregate(0L,
            (total, log) => total + Math.Min(Math.Max(0, log.Damage), long.MaxValue - total));
        mode.TotalStep = (int)Math.Min(int.MaxValue, mode.CurrentLogs.Sum(log => (long)Math.Max(0, log.Step)));
    }

    public static IEnumerable<NetSoloRaidMuseumLog> GetLogs(User user, int stageId, bool noLimit, bool current = false)
    {
        var stage = GetStage(user, stageId);
        var mode = noLimit ? stage.NoLimit : stage.Challenge;
        // The normal log endpoint represents the current/most recently completed
        // run. Keep it available for the result screen after the fifth team.
        var logs = current && mode.CurrentLogs.Count > 0 ? mode.CurrentLogs : mode.Logs;
        return logs.Select(x =>
        {
            var snapshot = x.Team.Count > 0 ? x.Team : CreateTeamSnapshot(user, stage, x.TeamNumber);
            return ToNetLog(x, snapshot);
        });
    }

    private static NetSoloRaidMuseumLog ToNetLog(SoloRaidMuseumLogData log, IEnumerable<TeamCharacterData> team) => new()
    {
        Damage = log.Damage,
        TeamNumber = log.TeamNumber,
        Team = { team.Select(ToMuseumTeamCharacter) },
    };

    public static NetUserSoloRaidMuseumStageInfo ToInfo(
        SoloRaidMuseumStageData stage, SoloRaidMuseumModeData mode, bool noLimit)
    {
        var nextMission = GameData.Instance.MuseumMissionTable.Values
            .Where(x => x.StageId == stage.StageId &&
                        x.ModeType == (noLimit ? MuseumStageModeType.NoLimit : MuseumStageModeType.Challenge))
            .OrderBy(x => x.Order)
            .FirstOrDefault(x => MissionProgress(mode, x.ConditionType) < MissionTargetValue(x));
        return new NetUserSoloRaidMuseumStageInfo
        {
            StageId = stage.StageId,
            BestDamage = mode.BestDamage,
            BestStep = mode.BestStep,
            TargetMissionId = nextMission?.Id ?? 0,
            TargetMissionProgress = nextMission is null ? 0 : MissionProgress(mode, nextMission.ConditionType),
            TargetMissionConditionValue = nextMission is null ? 0 : MissionTargetValue(nextMission),
            IsInProgress = mode.IsInProgress,
        };
    }

    public static NetSoloRaidMuseumJoinData JoinData(SoloRaidMuseumModeData mode)
    {
        NetSoloRaidMuseumJoinData result = new();
        result.CsnList.AddRange(mode.CurrentLogs.SelectMany(x => x.Team).Select(x => x.Csn).Where(x => x > 0));
        return result;
    }

    private static IEnumerable<NetTeamData> GetTeams(User user, SoloRaidMuseumStageData stage)
    {
        if (stage.Teams.Any(x => x.Slots.Any(slot => slot.Value > 0)))
            return stage.Teams.Select(x => x.Clone()).ToList();

        // Compatibility with data written before museum teams became stage-scoped.
        var museumTeamType = (int)TeamType.SoloRaidMuseum;
        if (user.UserTeams.TryGetValue(museumTeamType, out var museumTeams) &&
            museumTeams.Teams.Any(x => x.Slots.Any(slot => slot.Value > 0)))
            return museumTeams.Teams.Select(x => x.Clone()).ToList();

        // Only account-owned characters are safe here. Other content presets may
        // contain temporary/support CSNs which the museum client cannot resolve.
        NetTeamData fallback = new() { TeamNumber = 1 };
        var characters = user.Characters.Take(5).ToList();
        for (var i = 0; i < characters.Count; i++)
            // NetTeamSlot.ValueType == 1 means a temporary support character.
            // Account-owned character serial numbers must use the default value 0.
            fallback.Slots.Add(new NetTeamSlot { Slot = i + 1, Value = characters[i].Csn, ValueType = 0 });
        return fallback.Slots.Count > 0 ? [fallback] : [];
    }

    private static ILookup<int, (int StageId, User Player, long Damage)> GetChallengeRankings(HashSet<int> stageIds)
    {
        using var context = GameContext.CreateNew();
        var accounts = context.Users.Select(account => account.ID).ToHashSet();
        var scores = new List<(int StageId, User Player, long Damage)>();
        foreach (var player in JsonDb.Instance.Users.ToArray())
        {
            if (!accounts.Contains(player.ID))
                continue;

            lock (player)
            {
                foreach (var (stageId, stage) in player.SoloRaidMuseumData)
                {
                    if (stageIds.Contains(stageId) && stage.Challenge.BestDamage > 0)
                        scores.Add((stageId, player, stage.Challenge.BestDamage));
                }
            }
        }

        return scores.ToLookup(entry => entry.StageId);
    }

    public static ResGetSoloRaidMuseumRankerSquad GetRankerSquad(int stageId, long targetUsn)
    {
        var response = new ResGetSoloRaidMuseumRankerSquad();
        if (targetUsn <= 0 || !GameData.Instance.MuseumStageTable.ContainsKey(stageId))
            return response;

        using var context = GameContext.CreateNew();
        var accountId = (ulong)targetUsn;
        if (!context.Users.Any(account => account.ID == accountId))
            return response;

        var player = JsonDb.Instance.Users.FirstOrDefault(user => user.ID == accountId);
        if (player is null)
            return response;

        lock (player)
        {
            if (player.SoloRaidMuseumData.TryGetValue(stageId, out var stage) && stage.Challenge.BestDamage > 0)
                response.SquadList.AddRange(stage.Challenge.Logs.Select(log => ToNetLog(log, log.Team)));
        }

        return response;
    }

    private static long GetCommonWaveHp(MuseumStageRecord_Raw stage) =>
        GameData.Instance.MuseumCommonStageHpGroupTable.Values
            .Where(entry => entry.Group == stage.SoloRaidStageHpGroup)
            .Sum(entry => entry.HpValue);

    // The client subtracts the common waves' HP from Hall of Fame scores.
    private static long ToHallOfFameDamage(long damage, long commonHp) =>
        damage + Math.Min(commonHp, long.MaxValue - damage);

    private static NetWholeUserData CreateMuseumRankingProfile(User player, IReadOnlyDictionary<ulong, string> guildNames)
    {
        var profile = LobbyHandler.CreateWholeUserDataFromDbUser(player);
        profile.GuildName = guildNames.GetValueOrDefault(player.ID, "");
        return profile;
    }

    private static NetPastWholeUserData CreatePastUserData(NetWholeUserData current)
    {
        return new NetPastWholeUserData
        {
            Usn = current.Usn,
            Nickname = current.Nickname,
            Icon = current.Icon,
            IconPrism = current.IconPrism,
            Frame = current.Frame,
            UserTitleId = current.UserTitleId,
            GuildName = current.GuildName,
        };
    }

    public static bool RefreshNoLimitUnlock(SoloRaidMuseumStageData stage)
    {
        stage.IsNoLimitUnlocked = HasClearedChallenge(stage.StageId, stage.Challenge.BestDamage);
        return stage.IsNoLimitUnlocked;
    }

    private static bool HasClearedChallenge(int stageId, long bestDamage)
    {
        var noLimitMode = GameData.Instance.MuseumStageModeTable.Values.FirstOrDefault(x =>
            x.StageId == stageId && x.ModeType == MuseumStageModeType.NoLimit);
        var finalMission = noLimitMode is null
            ? null
            : GameData.Instance.MuseumMissionTable.GetValueOrDefault(noLimitMode.ModeOpenCondition);
        return finalMission is not null && bestDamage >= MissionTargetValue(finalMission);
    }

    private static int GetNoLimitStep(int stageId, long damage)
    {
        var mode = GameData.Instance.MuseumStageModeTable.Values.FirstOrDefault(x =>
            x.StageId == stageId && x.ModeType == MuseumStageModeType.NoLimit);
        if (mode is null) return 1;

        // MonsterStageLvChangeTable.GetStep on the client returns step 1 for zero
        // damage, otherwise the row whose damage interval contains this team's
        // damage. The final row has max=0 and is an open-ended interval.
        return GameData.Instance.MonsterStageLvChangeTable.Values
            .Where(x => x.Group == mode.MonsterStageLvChangeGroup)
            .OrderBy(x => x.ConditionValueMin)
            .LastOrDefault(x => damage >= x.ConditionValueMin)?.Step ?? 1;
    }

    public static bool HasUnreceivedMission(SoloRaidMuseumStageData stage, bool noLimit)
    {
        var mode = noLimit ? stage.NoLimit : stage.Challenge;
        var received = noLimit ? stage.ReceivedNoLimitMissions : stage.ReceivedChallengeMissions;
        var modeType = noLimit ? MuseumStageModeType.NoLimit : MuseumStageModeType.Challenge;
        return GameData.Instance.MuseumMissionTable.Values.Any(x =>
            x.StageId == stage.StageId && x.ModeType == modeType && !received.Contains(x.Id) &&
            MissionProgress(mode, x.ConditionType) >= MissionTargetValue(x));
    }

    public static long MissionTargetValue(MuseumMissionRecord_Raw mission)
    {
        if (mission.ConditionType != MuseumMissionConditionType.GetTotalDamageRanker)
            return mission.ConditionValue;

        var rankMissions = GameData.Instance.MuseumMissionTable.Values
            .Where(x => x.StageId == mission.StageId &&
                        x.ModeType == MuseumStageModeType.Challenge &&
                        x.ConditionType == MuseumMissionConditionType.GetTotalDamageRanker)
            .OrderBy(x => x.Order)
            .ToList();
        var index = rankMissions.FindIndex(x => x.Id == mission.Id);
        if (index < 0) return long.MaxValue;
        return GameData.Instance.MuseumMissionTable.Values
            .Where(x => x.StageId == mission.StageId &&
                        x.ModeType == MuseumStageModeType.Challenge &&
                        x.ConditionType == MuseumMissionConditionType.GetTotalDamage)
            .OrderBy(x => x.ConditionValue)
            .TakeLast(rankMissions.Count)
            .Select(x => x.ConditionValue)
            .ElementAtOrDefault(index);
    }

    private static List<TeamCharacterData> CreateTeamSnapshot(User user, SoloRaidMuseumStageData stage, int teamNumber)
    {
        var team = GetTeams(user, stage).FirstOrDefault(x => x.TeamNumber == teamNumber);
        if (team is null) return [];
        return team.Slots.Where(x => x.Value > 0).Select(slot =>
        {
            var character = user.Characters.FirstOrDefault(x => x.Csn == slot.Value);
            return new TeamCharacterData
            {
                Slot = slot.Slot,
                Csn = slot.Value,
                Tid = character?.Tid ?? (int)slot.Value,
                Lv = character?.Level ?? 1,
                Combat = 0,
                CostumeId = character?.CostumeId ?? 0,
            };
        }).ToList();
    }

    private static NetSoloRaidMuseumTeamCharacter ToMuseumTeamCharacter(TeamCharacterData character) => new()
    {
        Slot = character.Slot,
        Tid = character.Tid,
        Lv = character.Lv,
        Combat = character.Combat,
        CostumeId = character.CostumeId,
    };

    private static SoloRaidMuseumLogData CloneLog(SoloRaidMuseumLogData log) => new()
    {
        Damage = log.Damage,
        Step = log.Step,
        TeamNumber = log.TeamNumber,
        Team = log.Team.Select(x => new TeamCharacterData
        {
            Slot = x.Slot,
            Csn = x.Csn,
            Tid = x.Tid,
            Lv = x.Lv,
            Combat = x.Combat,
            CostumeId = x.CostumeId,
        }).ToList(),
    };

    private static NetUserSoloRaidMuseumStageMode ToMode(SoloRaidMuseumStageData stage) => new()
    {
        StageId = stage.StageId,
        StageMode = stage.StageMode,
        IsNoLimitUnlocked = stage.IsNoLimitUnlocked,
    };

    public static long MissionProgress(SoloRaidMuseumModeData mode, MuseumMissionConditionType type) =>
        type == MuseumMissionConditionType.GetTotalStageStep ? mode.BestStep : mode.BestDamage;
}
