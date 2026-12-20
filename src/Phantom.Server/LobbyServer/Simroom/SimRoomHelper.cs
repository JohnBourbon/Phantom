using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using Google.Protobuf.WellKnownTypes;
using log4net;
using Newtonsoft.Json;

namespace Phantom.Server.LobbyServer.Simroom;

public static class SimRoomHelper
{
    private static readonly ILog log = LogManager.GetLogger(typeof(SimRoomHelper));

    /// <summary>
    /// Get SimRoomEvent By User or DifficultyId and ChapterId
    /// </summary>
    /// <param name="user"> User </param>
    /// <param name="difficultyId"> DifficultyId </param>
    /// <param name="chapterId"> ChapterId </param>
    /// <param name="overclockOptionList"> OverclockOptionList </param>
    /// <param name="overclockSeason"> OverclockSeason </param>
    /// <param name="overclockSubSeason"> OverclockSubSeason </param>
    /// <returns>The list of NetSimRoomEvent</returns>
    public static List<NetSimRoomEvent> GetSimRoomEvents(User user, int difficultyId = 0, int chapterId = 0,
    List<int>? overclockOptionList = null, int overclockSeason = 0, int overclockSubSeason = 0)
    {

        bool isOverclock = overclockSeason > 0 && overclockSubSeason > 0;

        List<NetSimRoomEvent> netSimRooms = [];
        int currentDifficulty = user.ResetableData.SimRoomData.CurrentDifficulty;
        int currentChapter = user.ResetableData.SimRoomData.CurrentChapter;
        int currentOCSeason = isOverclock ? overclockSeason : 0;

        if (difficultyId > 0) currentDifficulty = difficultyId;
        if (chapterId > 0) currentChapter = chapterId;

        var events = user.ResetableData.SimRoomData.Events;
        if (events.Count > 0)
        {
            return [.. events.Select(MToNet)];
        }

        var simRoomChapter = GameData.Instance.SimulationRoomChapterTable.Values
            .FirstOrDefault(x => x.Chapter == currentChapter && x.DifficultyId == currentDifficulty);
        log.Debug($"Fond SimulationRoomChapter Chapter: {currentChapter}, DifficultyId: {currentDifficulty} Data: {JsonConvert.SerializeObject(simRoomChapter)}");

        var buffPreviewRecords = GameData.Instance.SimulationRoomBuffPreviewTable.Values.ToList();
        var simRoomBattleEventRecords = GameData.Instance.SimulationRoomBattleEventTable.Values.ToList();
        var simRoomSelectionEventRecords = GameData.Instance.SimulationRoomSelectionEventTable.Values.ToList();
        var simRoomSelectionEventGroupRecords = GameData.Instance.SimulationRoomSelectionGroupTable.Values.ToList();

        if (simRoomChapter is null) return netSimRooms;

        int battleEventGroup = GetBattleEventGroup(overclockOptionList, isOverclock);
        bool isHardBattle = GetIsHardBattle(overclockOptionList, isOverclock);
        var battlePool = simRoomBattleEventRecords.Where(record => isOverclock
            ? record.UseOcMode && record.UseSeasonId == currentOCSeason
            : !record.UseOcMode &&
                MatchesCondition(record.DifficultyConditionType, record.DifficultyConditionValue, simRoomChapter.DifficultyId) &&
                MatchesCondition(record.ChapterConditionType, record.ChapterConditionValue, simRoomChapter.Chapter))
            .ToList();
        if (isOverclock)
        {
            if (battleEventGroup == 0 && !battlePool.Any(record => record.BattleEventGroup == 0))
                battleEventGroup = battlePool.Select(record => record.BattleEventGroup).DefaultIfEmpty().Min();
            battlePool.RemoveAll(record => record.BattleEventGroup != battleEventGroup);
        }
        buffPreviewRecords.RemoveAll(preview => !battlePool.Any(record => record.EventType == preview.EventType));

        for (int i = 1; i <= simRoomChapter.StageValue; i++)
        {
            if (i == simRoomChapter.StageValue) // BossBattle
            {
                var battleBuffPreviews = buffPreviewRecords.Where(x =>
                    x.EventType is SimulationRoomEvent.BossBattle).ToList();
                var randomBuffPreview = GetRandomItems(battleBuffPreviews, 1);
                if (randomBuffPreview.Count == 0)
                    return [];
                var simRoomBattleEvent = CreateSimRoomBattleEvent(simRoomChapter, i, 1, battlePool, randomBuffPreview[0]);
                events.Add(NetToM(simRoomBattleEvent));
                netSimRooms.Add(simRoomBattleEvent);
            }
            else if (i == simRoomChapter.StageValue - 1) // Selection
            {
                // Maintenance Selection
                var simRoomSelectionEventRecord = simRoomSelectionEventRecords.OrderBy(x => x.Id).ToList()
                    .FindLast(x => x.EventType is SimulationRoomEvent.Maintenance);

                var simRoomEvent = new NetSimRoomEvent()
                {
                    Location = new NetSimRoomEventLocationInfo { Chapter = simRoomChapter.Chapter, Stage = i, Order = 1 },
                };

                if (simRoomSelectionEventRecord is not null)
                {
                    simRoomEvent.Selection = new NetSimRoomSelectionEvent
                    {
                        Id = simRoomSelectionEventRecord.Id,
                        SelectedNumber = 1
                    };
                    var groupRecordsBySelectionGroupId = simRoomSelectionEventGroupRecords.FindAll(x => x.SelectionGroupId == simRoomSelectionEventRecord.SelectionGroupId);
                    foreach (var groupRecord in groupRecordsBySelectionGroupId)
                    {
                        simRoomEvent.Selection.Group.Add(new NetSimRoomSelectionGroupElement { SelectionNumber = groupRecord.SelectionNumber, Id = groupRecord.Id });
                    }
                }

                events.Add(NetToM(simRoomEvent));
                netSimRooms.Add(simRoomEvent);
                log.Debug($"stage: {i}, NetSimRoomEvent: {JsonConvert.SerializeObject(simRoomEvent)}");

                // Random
                var RandomSimRoomSelectionEventRecords = simRoomSelectionEventRecords.FindAll(x
                    => x.EventType is SimulationRoomEvent.RandomSelection or SimulationRoomEvent.EnhanceBuff);

                var RandomSimRoomSelectionEventRecord = GetRandomItems(RandomSimRoomSelectionEventRecords, 1);

                var RandomSimRoomEvent = new NetSimRoomEvent
                {
                    Location = new NetSimRoomEventLocationInfo { Chapter = simRoomChapter.Chapter, Stage = i, Order = 2 },
                };
                if (RandomSimRoomSelectionEventRecord != null && RandomSimRoomSelectionEventRecord.Count >= 1)
                {
                    RandomSimRoomEvent.Selection = new NetSimRoomSelectionEvent
                    {
                        Id = RandomSimRoomSelectionEventRecord[0].Id,
                        SelectedNumber = 2
                    };

                    var groupRecordsBySelectionGroupId = simRoomSelectionEventGroupRecords.FindAll(x
                        => x.SelectionGroupId == RandomSimRoomSelectionEventRecord[0].SelectionGroupId);

                    foreach (var groupRecord in groupRecordsBySelectionGroupId)
                    {
                        RandomSimRoomEvent.Selection.Group.Add(new NetSimRoomSelectionGroupElement { SelectionNumber = groupRecord.SelectionNumber, Id = groupRecord.Id });
                    }
                }

                events.Add(NetToM(RandomSimRoomEvent));
                netSimRooms.Add(RandomSimRoomEvent);
                log.Debug($"stage: {i}, NetSimRoomEvent: {JsonConvert.SerializeObject(RandomSimRoomEvent)}");
            }
            else
            {
                var battleBuffPreviews = buffPreviewRecords.FindAll(x
                    => x.EventType is SimulationRoomEvent.NormalBattle or SimulationRoomEvent.EliteBattle);
                if (isOverclock && isHardBattle)
                {
                    battleBuffPreviews = buffPreviewRecords.FindAll(x
                        => x.EventType is SimulationRoomEvent.EliteBattle);
                }
                var randomBuffPreview = GetRandomItems(battleBuffPreviews, 3);
                int order = 0;
                foreach (var simRoomBuffPreview in randomBuffPreview)
                {
                    order += 1;
                    var simRoomBattleEvent = CreateSimRoomBattleEvent(chapter: simRoomChapter, stage: i, order: order,
                        battlePool, simRoomBuffPreview);
                    events.Add(NetToM(simRoomBattleEvent));
                    netSimRooms.Add(simRoomBattleEvent);
                }
            }
        }
        if (events.Any(entry => entry.EventCase == (int)NetSimRoomEvent.EventOneofCase.Battle && entry.Battle.Id <= 0) ||
            events.GroupBy(entry => entry.Location.Stage).Count() != simRoomChapter.StageValue)
            return [];
        return netSimRooms;
    }

    /// <summary>
    /// Get BuffOptions By User And SimRoomEventLocationInfo
    /// </summary>
    /// <param name="user"> User </param>
    /// <param name="location"> NetSimRoomEventLocationInfo </param>
    /// <returns>List<int></returns>
    public static List<int> GetBuffOptions(User user, NetSimRoomEventLocationInfo location)
    {
        var events = user.ResetableData.SimRoomData.Events;
        var simRoomEventIndex = events.FindIndex(x => x.Location.Chapter == location.Chapter && x.Location.Stage == location.Stage && x.Location.Order == location.Order);
        if (simRoomEventIndex > -1)
        {
            var simRoomEvent = events[simRoomEventIndex];
            if (simRoomEvent.Battle.BuffOptions.Count > 0)
                return [.. simRoomEvent.Battle.BuffOptions];
            if (GameData.Instance.SimulationRoomBuffPreviewTable.TryGetValue(simRoomEvent.Battle.BuffPreviewId, out var buffPreview))
            {
                log.Debug($"SimRoomBuffPreview: {JsonConvert.SerializeObject(buffPreview)}");
                List<SimulationRoomBuffRecord> buffRecords = [];
                if (buffPreview.PreviewType is PreviewType.Bubble)
                {
                    var bubbleType = GetBubbleType(buffPreview.PreviewTarget);
                    buffRecords = [.. GameData.Instance.SimulationRoomBuffTable.Values
                            .Where(x => x.BubbleType == bubbleType
                            && x.Grade is SimulationRoomBuffGrade.SR or SimulationRoomBuffGrade.SSR )];
                }
                else if (buffPreview.PreviewType is PreviewType.MainTarget)
                {
                    var mainTarget = GetMainTarget(buffPreview.PreviewTarget);
                    buffRecords = [.. GameData.Instance.SimulationRoomBuffTable.Values
                            .Where(x => x.MainTarget == mainTarget
                            && x.Grade is SimulationRoomBuffGrade.SR or SimulationRoomBuffGrade.SSR)];
                }
                else if (buffPreview.PreviewType is PreviewType.Grade)
                {
                    buffRecords = [.. GameData.Instance.SimulationRoomBuffTable.Values
                            .Where(x => x.Grade == SimulationRoomBuffGrade.EPIC)];
                }
                else
                {
                    log.Warn($"Not Implement SimulationRoomBuffPreview.PreviewType: {buffPreview.PreviewType}");
                }
                var activeBuffs = SimRoomRun.ActiveBuffs(user.ResetableData.SimRoomData).ToHashSet();
                buffRecords.RemoveAll(buff => activeBuffs.Contains(buff.Id));
                if (buffRecords.Count > 0)
                {
                    var selectedBuffs = buffRecords.GetRandomItems(3);
                    log.Debug($"Selected Buffs: {JsonConvert.SerializeObject(selectedBuffs)}");

                    // user SimRoomEvent update
                    UpdateUserSimRoomEvent(user, simRoomEventIndex, events, battleProgress: (int)SimRoomBattleEventProgress.RewardWaiting, BuffOptions: [.. selectedBuffs.Select(x => x.Id)]);
                    return [.. selectedBuffs.Select(x => x.Id)];
                }
                else
                {
                    log.Warn($"Not Font SimulationRoomBuff");
                }
            }
        }
        else
        {
            log.Warn($"Not Font User.ResetableData.SimRoomData.Events");
        }

        return [];
    }

    /// <summary>
    /// Get TeamData By User Or SimRoomCharacterHp
    /// </summary>
    /// <param name="user"> User </param>
    /// <param name="teamNumber"> Int </param>
    /// <param name="remainingHps"> List<NetSimRoomCharacterHp> </param>
    /// <returns> NetTeamData </returns>
    public static NetTeamData GetTeamData(User user, int teamNumber, List<NetSimRoomCharacterHp>? remainingHps)
    {
        try
        {
            if (remainingHps is not null && remainingHps.Count > 0)
            {
                var team = new NetTeamData()
                {
                    TeamNumber = teamNumber
                };
                int slot = 1;
                foreach (var item in remainingHps)
                {
                    team.Slots.Add(new NetTeamSlot() { Slot = slot, Value = item.Csn });
                    slot += 1;
                }
                return team;
            }
            else
            {
                if (user.UserTeams.TryGetValue((int)TeamType.SimulationRoom, out var teamData))
                {
                    var team = teamData.Teams.FirstOrDefault(t => t.TeamNumber == teamNumber);
                    if (team is not null) return team;
                }
            }
        }
        catch (Exception e)
        {
            log.Error($"Get User Teams Exception: {e.Message}");
        }

        // default value is null
        return null;
    }

    /// <summary>
    /// Randomly select a specified number of elements from the list.
    /// </summary>
    public static List<T> GetRandomItems<T>(this List<T>? list, int count)
    {
        if (list is null || list.Count == 0)
            return [];

        // If the number of requests exceeds the list length, retrieve all.
        count = Math.Min(count, list.Count);

        return [.. list.OrderBy(_ => Random.Shared.Next()).Take(count)];
    }

    /// <summary>
    /// Create SimRoomBattleEvent
    /// </summary>
    /// <param name="chapter"> SimulationRoomChapterRecord </param>
    /// <param name="stage"></param>
    /// <param name="order"></param>
    /// <param name="simRoomBattleEventRecords"></param>
    /// <param name="randomBuffPreview"></param>
    /// <returns>NetSimRoomEvent</returns>
    private static NetSimRoomEvent CreateSimRoomBattleEvent(SimulationRoomChapterRecord chapter, int stage, int order,
        List<SimulationRoomBattleEventRecord> simRoomBattleEventRecords, SimulationRoomBuffPreviewRecord randomBuffPreview)
    {
        var simRoomEvent = new NetSimRoomEvent();
        var location = new NetSimRoomEventLocationInfo();
        var battle = new NetSimRoomBattleEvent();

        location.Chapter = chapter.Chapter;
        location.Stage = stage;
        location.Order = order;
        var simRoomBuffPreviewBattleEvents = simRoomBattleEventRecords.FindAll(x => x.EventType == randomBuffPreview.EventType);
        log.Debug($"EventType: {randomBuffPreview.EventType}, SimRoomBattleEventRecord Count: {simRoomBuffPreviewBattleEvents.Count}");
        var randomBattleEvents = GetRandomItems(simRoomBuffPreviewBattleEvents, 1);
        foreach (var battleEvent in randomBattleEvents)
        {
            battle.Id = battleEvent.Id;
            battle.RemainingTargetHealth = 10000;
            battle.BuffPreviewId = randomBuffPreview.Id;
        }

        simRoomEvent.Location = location;
        simRoomEvent.Battle = battle;
        log.Debug($"stage: {stage}, NetSimRoomEvent: {JsonConvert.SerializeObject(simRoomEvent)}");
        return simRoomEvent;
    }

    private static bool MatchesCondition(SimulationRoomConditionType type, int value, int actual) =>
        value <= 0 || (type == SimulationRoomConditionType.Select ? value == actual : value <= actual);

    public static NetSimRoomEvent MToNet(SimRoomEvent simRoomEvent)
    {
        var netSimRoomEvent = new NetSimRoomEvent
        {
            Selected = simRoomEvent.Selected,
        };
        if (simRoomEvent.Location is not null && simRoomEvent.Location.Chapter > 0)
        {
            netSimRoomEvent.Location = new NetSimRoomEventLocationInfo
            {
                Chapter = simRoomEvent.Location.Chapter,
                Stage = simRoomEvent.Location.Stage,
                Order = simRoomEvent.Location.Order
            };
        }

        if (simRoomEvent.Battle is not null && simRoomEvent.Battle.Id > 0)
        {
            netSimRoomEvent.Battle = new NetSimRoomBattleEvent
            {
                Id = simRoomEvent.Battle.Id,
                BuffOptions = { simRoomEvent.Battle.BuffOptions },
                Progress = (SimRoomBattleEventProgress)simRoomEvent.Battle.Progress,
                RemainingTargetHealth = simRoomEvent.Battle.RemainingTargetHealth,
                BuffPreviewId = simRoomEvent.Battle.BuffPreviewId,
            };
        }

        if (simRoomEvent.Selection is not null && simRoomEvent.Selection.Id > 0)
        {
            netSimRoomEvent.Selection = new NetSimRoomSelectionEvent
            {
                Id = simRoomEvent.Selection.Id,
                SelectedNumber = simRoomEvent.Selection.SelectedNumber,
            };
            simRoomEvent.Selection.Group.ForEach(g =>
            {
                netSimRoomEvent.Selection.Group.Add(new NetSimRoomSelectionGroupElement
                {
                    SelectionNumber = g.SelectionNumber,
                    Id = g.Id,
                    IsDone = SimRoomRun.IsEffectComplete(g),
                    RandomBuff = g.RandomBuff,
                });
            });
        }
        return netSimRoomEvent;
    }

    public static SimRoomEvent NetToM(NetSimRoomEvent simRoomEvent)
    {
        var netSimRoomEvent = new SimRoomEvent
        {
            Selected = simRoomEvent.Selected,
            EventCase = (int)simRoomEvent.EventCase,
        };
        if (simRoomEvent.Location is not null && simRoomEvent.Location.Chapter > 0)
        {
            netSimRoomEvent.Location = new SimRoomEventLocationInfo
            {
                Chapter = simRoomEvent.Location.Chapter,
                Stage = simRoomEvent.Location.Stage,
                Order = simRoomEvent.Location.Order
            };
        }

        if (simRoomEvent.Battle is not null && simRoomEvent.Battle.Id > 0)
        {
            netSimRoomEvent.Battle = new SimRoomBattleEvent
            {
                Id = simRoomEvent.Battle.Id,
                Progress = (int)simRoomEvent.Battle.Progress,
                RemainingTargetHealth = simRoomEvent.Battle.RemainingTargetHealth,
                BuffPreviewId = simRoomEvent.Battle.BuffPreviewId,
            };
            foreach (var item in simRoomEvent.Battle.BuffOptions)
            {
                netSimRoomEvent.Battle.BuffOptions.Add(item);
            }
        }

        if (simRoomEvent.Selection is not null && simRoomEvent.Selection.Id > 0)
        {
            netSimRoomEvent.Selection = new SimRoomSelectionEvent
            {
                Id = simRoomEvent.Selection.Id,
                SelectedNumber = simRoomEvent.Selection.SelectedNumber,
            };
            foreach (var g in simRoomEvent.Selection.Group)
            {
                netSimRoomEvent.Selection.Group.Add(new SimRoomSelectionGroupElement
                {
                    SelectionNumber = g.SelectionNumber,
                    Id = g.Id,
                    IsDone = g.IsDone,
                    RandomBuff = g.RandomBuff,
                });
            }
        }
        return netSimRoomEvent;
    }

    public static SimulationRoomBubbleType GetBubbleType(string previewTarget)
    {
        // Type_C
        switch (previewTarget)
        {
            case "Type_A":
                return SimulationRoomBubbleType.TypeA;
            case "Type_B":
                return SimulationRoomBubbleType.TypeB;
            case "Type_C":
                return SimulationRoomBubbleType.TypeC;
            case "Type_D":
                return SimulationRoomBubbleType.TypeD;
            default:
                log.Warn("Unknown preview target: " + previewTarget);
                return SimulationRoomBubbleType.TypeA;
        }
    }

    public static SimulationRoomBuffMainTarget GetMainTarget(string previewTarget)
    {
        // Shoot = 0, Attack = 1, Survive = 2
        switch (previewTarget)
        {
            case "Shoot":
                return SimulationRoomBuffMainTarget.Shoot;
            case "Attack":
                return SimulationRoomBuffMainTarget.Attack;
            case "Survive":
                return SimulationRoomBuffMainTarget.Survive;
            default:
                log.Warn("Unknown preview target: " + previewTarget);
                return SimulationRoomBuffMainTarget.Attack;
        }
    }

    public static int GetBattleEventGroup(List<int>? overclockOptionList = null, bool isOverclock = false)
    {
        return !isOverclock ? 0 : GetOverclockOptions(overclockOptionList)
            .SelectMany(option => option.OptionData ?? [])
            .Where(effect => effect.OptionFunction == SimulationRoomOcOptionFunction.BattleEventGroupChange)
            .Select(effect => effect.OptionValue).FirstOrDefault();
    }

    public static bool GetIsHardBattle(List<int>? overclockOptionList = null, bool isOverclock = false)
    {
        return isOverclock && GetOverclockOptions(overclockOptionList).Any(option =>
            option.OptionNameLocalkey?.EndsWith("_HARD_BATTLE_ONLY", StringComparison.OrdinalIgnoreCase) == true);
    }

    private static IEnumerable<SimulationRoomOverclockOptionRecord> GetOverclockOptions(List<int>? ids) =>
        GameData.Instance.SimulationRoomOcOptionTable.Values.Where(option => ids?.Contains(option.Id) == true)
            .OrderByDescending(option => option.OptionChangeOrder).ThenBy(option => option.Id);

    /// <summary>
    /// Update User SimRoomEvent Events
    /// </summary>
    public static void UpdateUserSimRoomEvent(User user, int index, List<SimRoomEvent> events,
        int selectionNumber = 0, int selectionGroupElementId = 0,
        bool isDone = false, int battleProgress = 0, List<int>? BuffOptions = null)
    {
        try
        {
            var simRoomEvent = events[index];
            // user SimRoomEvent update
            simRoomEvent.Selected = true;

            // Update Selection Group
            var groupIndex = simRoomEvent.Selection.Group.FindIndex(x => x.Id == selectionGroupElementId || x.SelectionNumber == selectionNumber);
            if (groupIndex > -1 && isDone)
            {
                var group = simRoomEvent.Selection.Group[groupIndex];
                group.IsDone = isDone;
                simRoomEvent.Selection.Group[groupIndex] = group;
            }
            else
            {
                log.Warn("Not Fond SimRoomSelectionEvent.Group");
            }

            // Udapte Battle Progress
            if (battleProgress > 0) simRoomEvent.Battle.Progress = battleProgress;

            // Update BuffOptions
            if (BuffOptions is not null && BuffOptions.Count > 0)
            {
                simRoomEvent.Battle.BuffOptions = BuffOptions;
            }

            events[index] = simRoomEvent;
            user.ResetableData.SimRoomData.Events = events;
            log.Debug($"UpdateUserSimRoomEvent After UserSimRoomEventData: {JsonConvert.SerializeObject(user.ResetableData.SimRoomData.Events)}");
        }
        catch (Exception e)
        {
            log.Error($"Update UserSimRoomEvent Events Exception: {e.Message}");
        }
    }

    public static List<SimRoomCharacterHp> UpdateUserRemainingHps(User user, List<NetSimRoomCharacterHp>? remainingHps = null, int teamNumber = 1, int hpValue = 10000)
    {
        try
        {
            var userRemainingHps = user.ResetableData.SimRoomData.RemainingHps ?? [];

            // Update from input parameters
            if (remainingHps?.Count > 0)
            {
                userRemainingHps = UpdateFromRemainingHps(userRemainingHps, remainingHps);
            }

            // Initialize team HPs
            userRemainingHps = InitializeTeamHps(user, userRemainingHps, teamNumber, hpValue);

            // Save and return
            user.ResetableData.SimRoomData.RemainingHps = userRemainingHps;
            return userRemainingHps;
        }
        catch (Exception e)
        {
            log.Error($"Update UserRemainingHps Exception: {e.Message}");
            log.Error($"Stack Trace: {e.StackTrace}");
            return user.ResetableData.SimRoomData.RemainingHps ?? [];
        }
    }

    private static List<SimRoomCharacterHp> UpdateFromRemainingHps(List<SimRoomCharacterHp> userRemainingHps, List<NetSimRoomCharacterHp> remainingHps)
    {
        var existingHpsDict = userRemainingHps.ToDictionary(x => x.Csn, x => x);

        foreach (var characterHp in remainingHps)
        {
            existingHpsDict[characterHp.Csn] = new SimRoomCharacterHp { Csn = characterHp.Csn, Hp = characterHp.Hp };
        }

        return [.. existingHpsDict.Values];
    }

    private static List<SimRoomCharacterHp> InitializeTeamHps(User user, List<SimRoomCharacterHp> userRemainingHps, int teamNumber, int hpValue)
    {
        if (!user.UserTeams.TryGetValue((int)TeamType.SimulationRoom, out var userTeam))
            return userRemainingHps;

        var team = userTeam.Teams.FirstOrDefault(x => x.TeamNumber == teamNumber);
        if (team == null)
            return userRemainingHps;

        var existingHpsDict = userRemainingHps.ToDictionary(x => x.Csn, x => x);

        foreach (var slot in team.Slots)
        {
            if (slot.Value > 0 && !existingHpsDict.ContainsKey(slot.Value))
            {
                existingHpsDict[slot.Value] = new SimRoomCharacterHp { Csn = slot.Value, Hp = hpValue };
            }
        }

        return [.. existingHpsDict.Values];
    }

    /// <summary>
    /// Received Reward
    /// </summary>
    /// <param name="user">User</param>
    /// <param name="difficultyId">int difficultyId</param>
    /// <param name="chapterId">int chapterId</param>
    /// <returns>NetRewardData</returns>
    public static NetRewardData? SimRoomReceivedReward(User user, int difficultyId, int chapterId)
    {
        // check if reward is received
        NetRewardData? reward = null;
        if (!IsRewardReceived(user, difficultyId, chapterId))
        {
            // get all chapter records for the current difficulty
            var chapterRecords = GameData.Instance.SimulationRoomChapterTable.Values
                .Where(x => x.DifficultyId < difficultyId || (x.DifficultyId == difficultyId && x.Chapter <= chapterId));

            if (chapterRecords.Any())
            {
                // get last received reward chapter
                var receivedRewardChapters = user.ResetableData.SimRoomData.ReceivedRewardChapters ?? [];
                var receivedRewardChapter = receivedRewardChapters
                    .OrderBy(x => x.Difficulty).ThenBy(x => x.Chapter).LastOrDefault();

                var receivedRewardChapterId = receivedRewardChapter?.Chapter ?? 0;
                var receivedRewardDifficultyId = receivedRewardChapter?.Difficulty ?? 0;

                reward = new NetRewardData();

                // 
                bool shouldAddRewardChapter = false;
                List<Reward_Data> IncrementalRewards = [];
                foreach (var chapter in chapterRecords)
                {
                    bool shouldCalculateReward = chapter.DifficultyId > receivedRewardDifficultyId ||
                        (chapter.DifficultyId == receivedRewardDifficultyId && chapter.Chapter > receivedRewardChapterId);

                    if (shouldCalculateReward)
                    {
                        CalculateIncrementalReward(ref IncrementalRewards, chapter.RewardId);
                    }

                    if (chapter.Chapter == chapterId && chapter.DifficultyId == difficultyId)
                    {
                        shouldAddRewardChapter = true;
                        user.AddTrigger(Trigger.SimulationRoomClearCount1Only, 1, chapter.Id);
                    }
                }

                if (shouldAddRewardChapter)
                {
                    AddRewardChapter(user, difficultyId, chapterId);
                }
                foreach (var item in IncrementalRewards)
                {
                    RewardUtils.AddSingleObject(user, ref reward, item.RewardId, item.RewardType, item.RewardValue);
                }
            }
        }
        return reward;
    }

    /// <summary>
    /// Overclock Received Reward
    /// </summary>
    /// <param name="user">User</param>
    /// <returns>NetRewardData</returns>
    public static (NetRewardData? Base, NetRewardData? Boost) SimRoomOverclockReceivedReward(User user, DateTimeOffset periodStart)
    {
        var currentSeasonData = user.ResetableData.SimRoomData.CurrentSeasonData;
        var data = GameData.Instance;
        if (!currentSeasonData.IsOverclock ||
            !data.SimulationRoomOcSeasonTable.TryGetValue(currentSeasonData.CurrentSeason, out var season) ||
            season.OverclockLevelGroup <= 0)
            return default;

        long periodStartTicks = periodStart.UtcDateTime.Ticks;
        var progress = currentSeasonData.RewardProgress;
        int lastOptionLevel = 0;
        Dictionary<int, int> boostClaimedLevels = [];
        if (progress is not null)
        {
            var periodScore = currentSeasonData.CurrentSubSeasonHighScore;
            bool claimedUnderOldCalendar = progress.PeriodStartTicks != SimRoomCalendar.GetRewardPeriodStart(
                new DateTimeOffset(progress.PeriodStartTicks, TimeSpan.Zero)).Ticks &&
                periodScore.Season == progress.Season &&
                periodScore.CreatedAt?.ToDateTimeOffset() >= periodStart &&
                periodScore.OptionLevel >= progress.HighestClaimedLevel;
            if (progress.Season == currentSeasonData.CurrentSeason &&
                (progress.PeriodStartTicks >= periodStartTicks || claimedUnderOldCalendar))
            {
                lastOptionLevel = progress.HighestClaimedLevel;
                boostClaimedLevels = new(progress.BoostClaimedLevels);
            }
        }
        else
        {
            // Older saves used the season record as the reward limit.
            var legacyScore = currentSeasonData.CurrentSeasonHighScore;
            if (legacyScore.Season == currentSeasonData.CurrentSeason &&
                legacyScore.CreatedAt?.ToDateTimeOffset() >= periodStart)
                lastOptionLevel = legacyScore.OptionLevel;
        }

        var currentOptionList = currentSeasonData.CurrentOptionList;
        int currentOptionLevel = GetOverclockOptions(currentOptionList).Sum(option => option.OptionOverclockLevel);
        if (currentOptionLevel > 0)
        {
            currentSeasonData.LatestOption = new()
            {
                Season = currentSeasonData.CurrentSeason,
                OptionLevel = currentOptionLevel,
                OptionList = [.. currentOptionList]
            };
        }

        var baseTiers = data.SimulationRoomOcLevelTable.Values
            .Where(tier => tier.GroupId == season.OverclockLevelGroup && tier.RewardId > 0)
            .Select(tier => (tier.OverclockLevel, tier.RewardId));
        List<Reward_Data> baseItems = [];
        int baseClaimedLevel = CollectOverclockRewardTiers(baseTiers, lastOptionLevel, currentOptionLevel, ref baseItems);

        List<Reward_Data> boostItems = [];
        if (user.SynchroDeviceUpgraded)
        {
            int synchroLevel = user.GetSynchroLevel();
            var boostGroups = data.BoostManagerTable.Values
                .Where(boost => boost.RewardPopupType == BoostManagerRewardPopupType.SimulationRoomOcReward &&
                    synchroLevel >= boost.RequiredLevel)
                .Select(boost => boost.BuffGroupId)
                .Distinct();
            foreach (int groupId in boostGroups)
            {
                var boostTiers = data.BoostBuffTable.Values
                    .Where(buff => buff.GroupId == groupId && buff.ConditionType == BoostBuffConditionType.SimulationRoomOcReward)
                    .Select(buff => (buff.ConditionId, buff.ConditionValue));
                int previousLevel = boostClaimedLevels.GetValueOrDefault(groupId);
                int claimedLevel = CollectOverclockRewardTiers(boostTiers, previousLevel, baseClaimedLevel, ref boostItems);
                if (claimedLevel > previousLevel)
                    boostClaimedLevels[groupId] = claimedLevel;
            }
        }

        var baseReward = GrantOverclockItems(user, baseItems);
        var boostReward = GrantOverclockItems(user, boostItems);
        currentSeasonData.RewardProgress = new(currentSeasonData.CurrentSeason, periodStartTicks, baseClaimedLevel)
        {
            BoostClaimedLevels = boostClaimedLevels
        };
        return (baseReward, boostReward);
    }

    private static int CollectOverclockRewardTiers(IEnumerable<(int Level, int RewardId)> tiers,
        int claimedLevel, int clearedLevel, ref List<Reward_Data> items)
    {
        int lastClaimedLevel = claimedLevel;
        foreach (var tier in tiers.Where(tier => tier.Level > claimedLevel && tier.Level <= clearedLevel)
            .GroupBy(tier => tier.Level).OrderBy(tier => tier.Key))
        {
            foreach (var entry in tier)
            {
                var reward = GameData.Instance.GetRewardTableEntry(entry.RewardId);
                if (reward?.Rewards is not { Length: > 0 } ||
                    !reward.Rewards.Any(item => item is not null && item.RewardValue > 0 && item.RewardType != RewardType.None))
                {
                    // Keep the checkpoint below the missing tier so it can be claimed later.
                    log.Warn($"Overclock reward {entry.RewardId} at Core Ratio {tier.Key} is missing or empty.");
                    return lastClaimedLevel;
                }
            }
            foreach (var entry in tier)
                CalculateIncrementalReward(ref items, entry.RewardId);
            lastClaimedLevel = tier.Key;
        }
        return lastClaimedLevel;
    }

    private static NetRewardData? GrantOverclockItems(User user, List<Reward_Data> items)
    {
        if (items.Count == 0) return null;
        var reward = new NetRewardData();
        foreach (var item in items)
            RewardUtils.AddSingleObject(user, ref reward, item.RewardId, item.RewardType, item.RewardValue);
        return reward;
    }

    /// <summary>
    /// Check if reward is received
    /// </summary>
    /// <returns>True if reward is received, otherwise false</returns>
    private static bool IsRewardReceived(User user, int difficultyId, int chapterId)
    {
        var isReceived = user.ResetableData.SimRoomData.ReceivedRewardChapters.Any(x => x.Chapter == chapterId && x.Difficulty == difficultyId);
        log.Debug($"IsRewardReceived (diff: {difficultyId}, chapter: {chapterId}): {isReceived}");
        return isReceived;
    }

    /// <summary>
    /// Add reward chapter
    /// </summary>
    private static void AddRewardChapter(User user, int difficulty, int chapter)
    {
        user.ResetableData.SimRoomData.ReceivedRewardChapters.Add(new SimRoomChapterInfo()
        {
            Difficulty = difficulty,
            Chapter = chapter
        });
    }

    /// <summary>
    /// Calculate incremental reward
    /// </summary>
    private static void CalculateIncrementalReward(ref List<Reward_Data> IncrementalRewards, int rewardId)
    {
        var rewardRecord = GameData.Instance.GetRewardTableEntry(rewardId);
        if (rewardRecord is not null && rewardRecord.Rewards.Length > 0)
        {
            foreach (var rewardItem in rewardRecord.Rewards.Where(x => x is not null && x.RewardValue > 0))
            {
                // If reward already exists, increment its value, otherwise add it to the list
                var rewardIndex = IncrementalRewards.FindIndex(x => x.RewardId == rewardItem.RewardId && x.RewardType == rewardItem.RewardType);
                if (rewardIndex > -1)
                {
                    IncrementalRewards[rewardIndex].RewardValue = IncrementalRewards[rewardIndex].RewardValue + rewardItem.RewardValue;
                }
                else
                {
                    IncrementalRewards.Add(new Reward_Data
                    {
                        RewardId = rewardItem.RewardId,
                        RewardType = rewardItem.RewardType,
                        RewardValue = rewardItem.RewardValue
                    });
                }
            }
        }
    }

    public static void UpdateOverclockHighScoreData(User user, NetSimRoomEventLocationInfo location,
        int subSeason, DateTimeOffset periodStart, DateTimeOffset now)
    {
        var room = user.ResetableData.SimRoomData;
        var season = room.CurrentSeasonData;
        if (!season.IsOverclock || !room.Events.Any(entry => entry.Location.Chapter == location.Chapter &&
            entry.Location.Stage == location.Stage && entry.Location.Order == location.Order &&
            entry.Battle.Progress == (int)SimRoomBattleEventProgress.RewardReceived &&
            entry.Battle.RemainingTargetHealth == 0 &&
            GameData.Instance.SimulationRoomBattleEventTable.GetValueOrDefault(entry.Battle.Id)?.EventType ==
                SimulationRoomEvent.BossBattle))
            return;

        int level = GetOverclockOptions(season.CurrentOptionList).Sum(option => option.OptionOverclockLevel);
        var score = new OverclockHighScoreData
        {
            Season = season.CurrentSeason,
            SubSeason = subSeason,
            OptionList = [.. season.CurrentOptionList],
            OptionLevel = level,
            CreatedAt = Timestamp.FromDateTimeOffset(now)
        };
        if (season.CurrentSeasonHighScore.Season != score.Season || level >= season.CurrentSeasonHighScore.OptionLevel)
            season.CurrentSeasonHighScore = score;
        if (season.CurrentSubSeasonHighScore.Season != score.Season ||
            season.CurrentSubSeasonHighScore.SubSeason != score.SubSeason ||
            !(season.CurrentSubSeasonHighScore.CreatedAt?.ToDateTimeOffset() >= periodStart) ||
            level >= season.CurrentSubSeasonHighScore.OptionLevel)
            season.CurrentSubSeasonHighScore = score;
        if (level >= 50)
            season.HasClearedLevel50 = true;
    }
}
