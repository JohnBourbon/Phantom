using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Services;
using Phantom.Server.Utils;


namespace Phantom.Server.LobbyServer.Event.Minigame.MPD;

internal static class MpdService
{
    internal static ResEnterMpdTitle Enter(User user)
    {
        var manager = Manager(user);
        ResEnterMpdTitle response;
        lock (user)
        {
            var state = ReadState(user, manager);
            response = new ResEnterMpdTitle
            {
                IsDailyRewarded = state.IsDailyRewarded,
                DailyRewardProgress = state.DailyRewardProgress,
                UpgradeCoin = state.UpgradeCoin,
                UserScore = state.HighScore,
                LastPlayedCharacterId = ResolveTitleCharacter(user, manager, state.LastPlayedCharacterId)
            };
            response.SkillLevels.Add(state.SkillLevels);
            response.MissionDataList.AddRange(Missions(state));
            response.CutsceneDataList.AddRange(state.Cutscenes
                .Where(x => GameData.Instance.EventMPDCutsceneTable.ContainsKey(x.Key))
                .OrderBy(x => x.Key)
                // Isolate the title transition from the new flag without changing saved cutscene state.
                .Select(x => new NetMpdCutsceneData { CutsceneId = x.Key, IsNew = x.Key != 2 && x.Value }));
            JsonDb.SaveMpd(user, manager.EventId, state);
        }
        // Read guild membership outside the account lock. Ranking reads one account at a time.
        var membership = GuildService.FindMembership(user.ID);
        response.IsInGuild = membership != null;
        if (membership != null)
        {
            var ranking = Rankings(user, manager.EventId, membership.Members.Select(x => x.UserId));
            response.UserRank = ranking.UserRankingData?.Rank ?? 0;
        }
        return response;
    }

    private static int ResolveTitleCharacter(User user, EventMPDManagerRecord manager, int lastPlayedId)
    {
        var characters = GameData.Instance.EventMPDCharacterTable;
        if (characters.TryGetValue(lastPlayedId, out var lastPlayed) &&
            IsUnlocked(user, manager, lastPlayed.OpenConditionTime))
            return lastPlayedId;

        int fallbackId = characters.Values
            .Where(x => IsUnlocked(user, manager, x.OpenConditionTime))
            .OrderBy(x => x.CharacterOrder).ThenBy(x => x.Id)
            .Select(x => x.Id).FirstOrDefault();

        if (lastPlayedId != 0 || fallbackId == 0)
            Logging.Warn($"[mpd-enter] Event {manager.EventId}: saved character {lastPlayedId} unavailable; title character {fallbackId}.");
        return fallbackId;
    }

    internal static ResGetMpdRedDotData RedDot(User user)
    {
        var manager = Manager(user);
        lock (user)
        {
            var state = ReadState(user, manager);
            var response = new ResGetMpdRedDotData
            {
                IsDailyRewarded = state.IsDailyRewarded,
                MissionRewardExists = GameData.Instance.EventMPDMissionTable.Values.Any(mission =>
                    !state.ClaimedMissions.Contains(mission.Id) && IsUnlocked(user, manager, mission.ConditionTime) &&
                    Progress(state, mission.MissionType) >= mission.ConditionValue)
            };
            JsonDb.SaveMpd(user, manager.EventId, state);
            return response;
        }
    }

    internal static ResFinishMpd Finish(User user, ReqFinishMpd request, string? packetNonce)
    {
        var manager = Manager(user);
        lock (user)
        {
            var state = ReadState(user, manager);


            if (packetNonce != null && state.FinishPacketReceipts.TryGetValue(packetNonce, out var receipt))
                return ResFinishMpd.Parser.ParseFrom(Convert.FromBase64String(receipt));

            var response = new ResFinishMpd
            {
                IsDailyRewarded = state.IsDailyRewarded,
                DailyRewardProgress = state.DailyRewardProgress
            };
            var data = GameData.Instance;
            if (!data.EventMPDCharacterTable.TryGetValue(request.CharacterId, out var character) ||
                !IsUnlocked(user, manager, character.OpenConditionTime) ||
                request.Score < 0 || request.CoinCount < 0 || request.FuelCount < 0 ||
                request.DistanceCount < 0 || request.PlayDuration < 0 || request.FeverCount < 0 ||
                !Enum.IsDefined(request.EndReason) ||
                (request.IsRevived && state.SkillLevels.GetValueOrDefault((int)MPDSkillType.ExtraLife) == 0))
            {
                Logging.Warn("Rejected invalid MPD result.");
                return response;
            }

            response.Grade = Grade(request.Score);

            state.TotalPlays = checked(state.TotalPlays + 1);
            state.CharacterPlays[(int)character.CharacterType] =
                checked(state.CharacterPlays.GetValueOrDefault((int)character.CharacterType) + 1);
            state.TotalCoins = checked(state.TotalCoins + request.CoinCount);
            state.TotalFuel = checked(state.TotalFuel + request.FuelCount);
            state.TotalScore = checked(state.TotalScore + request.Score);
            state.HighScore = Math.Max(state.HighScore, request.Score);
            state.LastPlayedCharacterId = request.CharacterId;

            int dailyTarget = Math.Max(0, manager.DailyRewardPoint);
            state.DailyRewardProgress = (int)Math.Min(dailyTarget, (long)state.DailyRewardProgress + request.Score);
            User? inventory = null;
            if (!state.IsDailyRewarded && state.DailyRewardProgress >= dailyTarget)
            {
                var reward = Reward(manager.DailyRewardId);
                inventory = CopyInventory(user);
                response.DailyReward = RewardUtils.RegisterRewardsForUser(inventory, reward);
                state.IsDailyRewarded = true;
            }
            response.IsDailyRewarded = state.IsDailyRewarded;
            response.DailyRewardProgress = state.DailyRewardProgress;
            response.CutsceneId = UnlockCutscene(state, character.CharacterType);
            if (packetNonce != null)
                state.FinishPacketReceipts[packetNonce] = Convert.ToBase64String(response.ToByteArray());
            JsonDb.SaveMpd(user, manager.EventId, state, inventory);
            return response;
        }
    }

    internal static ResObtainMpdMissionReward Claim(User user, ReqObtainMpdMissionReward request)
    {
        var manager = Manager(user);
        lock (user)
        {
            var state = ReadState(user, manager);
            var response = new ResObtainMpdMissionReward { Reward = new NetRewardData() };
            User? inventory = null;
            foreach (int id in request.MissionIdList.Distinct())
            {
                var data = GameData.Instance;
                if (!data.EventMPDMissionTable.TryGetValue(id, out var mission) ||
                    state.ClaimedMissions.Contains(id) || !IsUnlocked(user, manager, mission.ConditionTime) ||
                    Progress(state, mission.MissionType) < mission.ConditionValue ||
                    mission.MpdItemRewardValue < 0)
                    continue;
                if (mission.MpdItemRewardId != 0 &&
                    (!data.EventMPDItemTable.TryGetValue(mission.MpdItemRewardId, out var item) ||
                        item.ItemType != MPDItemType.UpgradeCoin))
                    throw new InvalidOperationException("Unsupported MPD mission currency.");
                if (mission.RewardId > 0)
                {
                    var reward = Reward(mission.RewardId);
                    inventory ??= CopyInventory(user);
                    response.Reward.MergeFrom(RewardUtils.RegisterRewardsForUser(inventory, reward));
                }
                if (mission.MpdItemRewardId != 0)
                    state.UpgradeCoin = checked(state.UpgradeCoin + mission.MpdItemRewardValue);
                state.ClaimedMissions.Add(id);
            }
            response.AfterUpgradeCoin = state.UpgradeCoin;
            response.MissionDataList.AddRange(Missions(state));
            JsonDb.SaveMpd(user, manager.EventId, state, inventory);
            return response;
        }
    }

    internal static ResUpgradeMpdSkill Upgrade(User user, int skillType)
    {
        var manager = Manager(user);
        lock (user)
        {
            var state = ReadState(user, manager);
            int current = state.SkillLevels.GetValueOrDefault(skillType);
            var next = GameData.Instance.EventMPDSkillTable.Values.FirstOrDefault(x =>
                (int)x.SkillType == skillType && x.SkillLevel == current + 1);
            if (next != null && IsUnlocked(user, manager, next.UnlockConditionDate) &&
                next.ConditionItemValue >= 0 && state.UpgradeCoin >= next.ConditionItemValue &&
                (next.ConditionItemValue == 0 ||
                    (GameData.Instance.EventMPDItemTable.TryGetValue(next.ConditionItem, out var item) &&
                        item.ItemType == MPDItemType.UpgradeCoin)))
            {
                state.UpgradeCoin -= next.ConditionItemValue;
                state.SpentUpgradeCoin = checked(state.SpentUpgradeCoin + next.ConditionItemValue);
                state.SkillLevels[skillType] = next.SkillLevel;
            }
            var response = new ResUpgradeMpdSkill { AfterUpgradeCoin = state.UpgradeCoin };
            response.AfterSkillLevels.Add(state.SkillLevels);
            JsonDb.SaveMpd(user, manager.EventId, state);
            return response;
        }
    }

    internal static ResResetMpdSkill ResetSkills(User user)
    {
        var manager = Manager(user);
        lock (user)
        {
            var state = ReadState(user, manager);
            state.UpgradeCoin = checked(state.UpgradeCoin + state.SpentUpgradeCoin);
            state.SpentUpgradeCoin = 0;
            foreach (int type in state.SkillLevels.Keys.ToArray())
                state.SkillLevels[type] = 0;
            var response = new ResResetMpdSkill { AfterUpgradeCoin = state.UpgradeCoin };
            response.AfterSkillLevels.Add(state.SkillLevels);
            JsonDb.SaveMpd(user, manager.EventId, state);
            return response;
        }
    }

    internal static ResSetMpdCutsceneAsSeen Seen(User user, IEnumerable<int> ids)
    {
        var manager = Manager(user);
        lock (user)
        {
            var state = ReadState(user, manager);
            foreach (int id in ids.Distinct())
                if (state.Cutscenes.ContainsKey(id))
                    state.Cutscenes[id] = false;
            JsonDb.SaveMpd(user, manager.EventId, state);
            return new ResSetMpdCutsceneAsSeen();
        }
    }

    internal static ResGetMpdUnionRanking UnionRanking(User user)
    {
        var manager = Manager(user);
        var membership = GuildService.FindMembership(user.ID);
        return Rankings(user, manager.EventId, membership?.Members.Select(x => x.UserId) ?? []);
    }

    private static ResGetMpdUnionRanking Rankings(User user, int eventId, IEnumerable<ulong> memberIds)
    {
        var scores = new List<(User User, int Score)>();
        foreach (ulong id in memberIds)
        {
            var member = JsonDb.GetUser(id);
            if (member == null)
                continue;
            lock (member)
            {
                if (member.MpdEvents.TryGetValue(eventId, out var state) && state.TotalPlays > 0)
                    scores.Add((member, state.HighScore));
            }
        }
        var ordered = scores.OrderByDescending(x => x.Score).ThenBy(x => x.User.ID).ToArray();
        var response = new ResGetMpdUnionRanking
        {
            UserRankingData = new NetMpdRankingData
            {
                User = LobbyHandler.CreateWholeUserDataFromDbUser(user.ID)
            }
        };
        lock (user)
            if (user.MpdEvents.TryGetValue(eventId, out var current))
                response.UserRankingData.Score = current.HighScore;
        int rank = 0;
        for (int i = 0; i < ordered.Length; i++)
        {
            if (i == 0 || ordered[i].Score != ordered[i - 1].Score)
                rank = i + 1;
            var entry = new NetMpdRankingData
            {
                Rank = rank, Score = ordered[i].Score,
                User = LobbyHandler.CreateWholeUserDataFromDbUser(ordered[i].User.ID)
            };
            response.RankingDataList.Add(entry);
            if (ordered[i].User.ID == user.ID)
                response.UserRankingData = entry;
        }
        return response;
    }

    private static EventMPDManagerRecord Manager(User user)
    {
        var data = GameData.Instance;
        var active = EventHelper.GetLobbyPrivateBannerData(user).Select(x => x.EventId).ToHashSet();
        return data.EventMPDManagerTable.Values
            .OrderByDescending(x => active.Contains(x.EventId) ||
                (data.eventManagers.TryGetValue(x.EventId, out var evt) &&
                    (active.Contains(evt.ParentsEventId) || active.Contains(evt.SetField))))
            .ThenByDescending(x => x.Id).FirstOrDefault()
            ?? throw new InvalidOperationException("MPD static data is missing.");
    }

    private static MpdEventState ReadState(User user, EventMPDManagerRecord manager)
    {
        var state = user.MpdEvents.TryGetValue(manager.EventId, out var previous)
            ? previous.Copy() : new MpdEventState();
        int day = User.GetDailyMissionDay(DateTime.UtcNow).DayNumber;
        if (state.DailyDay < day)
        {
            state.DailyDay = day;
            state.FinishPacketReceipts.Clear();
            state.DailyRewardProgress = 0;
            state.IsDailyRewarded = false;
        }
        foreach (var type in GameData.Instance.EventMPDSkillTable.Values.Select(x => (int)x.SkillType).Distinct())
            state.SkillLevels.TryAdd(type, 0);
        foreach (var scene in GameData.Instance.EventMPDCutsceneTable.Values
            .Where(x => x.ConditionType == MPDCutsceneConditionType.None))
            state.Cutscenes.TryAdd(scene.Id, true);
        return state;
    }

    private static bool IsUnlocked(User user, EventMPDManagerRecord manager, int days)
    {
        if (days <= 0)
            return true;
        var start = new DateTime(EventHelper.GetStartDate(user, manager.EventId), DateTimeKind.Utc);
        return User.GetDailyMissionDay(DateTime.UtcNow).DayNumber - User.GetDailyMissionDay(start).DayNumber >= days;
    }

    private static IEnumerable<NetMpdMissionData> Missions(MpdEventState state) =>
        GameData.Instance.EventMPDMissionTable.Values.OrderBy(x => x.MissionOrder).Select(x =>
            new NetMpdMissionData
            {
                MissionId = x.Id,
                Progress = (int)Math.Clamp(Progress(state, x.MissionType), 0L, int.MaxValue),
                IsReceived = state.ClaimedMissions.Contains(x.Id)
            });

    private static long Progress(MpdEventState state, MPDMissionType type) => type switch
    {
        MPDMissionType.GamePlayCount => state.TotalPlays,
        MPDMissionType.MPRPlayCount => state.CharacterPlays.GetValueOrDefault((int)MPDCharacterType.MPR),
        MPDMissionType.MDRPlayCount => state.CharacterPlays.GetValueOrDefault((int)MPDCharacterType.MDR),
        MPDMissionType.MMRPlayCount => state.CharacterPlays.GetValueOrDefault((int)MPDCharacterType.MMR),
        MPDMissionType.GetCoinCount => state.TotalCoins,
        MPDMissionType.GetFuelCount => state.TotalFuel,
        MPDMissionType.PointCount => state.TotalScore,
        _ => 0
    };

    private static MpdGrade Grade(int score)
    {
        var data = GameData.Instance.EventMPDConfigTable;
        foreach (var (key, grade) in new[]
            { ("s_grade_min", MpdGrade.S), ("a_grade_min", MpdGrade.A), ("b_grade_min", MpdGrade.B) })
        {
            if (!data.TryGetValue(key, out var threshold))
                throw new InvalidOperationException("MPD grade thresholds are missing.");
            if (score >= threshold.Value)
                return grade;
        }
        return MpdGrade.C;
    }

    private static int UnlockCutscene(MpdEventState state, MPDCharacterType character)
    {
        var condition = character switch
        {
            MPDCharacterType.MDR => MPDCutsceneConditionType.MDRPlay,
            MPDCharacterType.MMR => MPDCutsceneConditionType.MMRPlay,
            MPDCharacterType.MPR => MPDCutsceneConditionType.MPRPlay,
            _ => MPDCutsceneConditionType.None
        };
        var available = GameData.Instance.EventMPDCutsceneTable.Values
            .Where(x => x.ConditionType == condition).ToArray();
        if (available.Length == 0)
            return 0;
        var remaining = available.Where(x => !state.Cutscenes.ContainsKey(x.Id)).ToArray();
        var pool = remaining.Length > 0 ? remaining : available;
        int id = pool[Random.Shared.Next(pool.Length)].Id;
        state.Cutscenes.TryAdd(id, true);
        return id;
    }

    private static User CopyInventory(User user) => new()
    {
        Items = user.Items.Select(x => x.CopyForInventoryReward()).ToList(),
        Currency = new(user.Currency),
        BackgroundList = new(user.BackgroundList),
        StickerList = new(user.StickerList)
    };

    private static RewardRecord Reward(int id)
    {
        var reward = GameData.Instance.GetRewardTableEntry(id)
            ?? throw new InvalidOperationException($"Unknown MPD reward {id}.");
        // MPD rewards include inventory materials, currency and profile card objects.
        // Reject unsupported configuration before modifying the real inventory.
        if (reward.UserExp != 0 || reward.CharacterExp != 0 || reward.Rewards.Any(x =>
            x.RewardType is not (RewardType.None or RewardType.Currency or RewardType.Item or RewardType.ProfileCardObject) ||
            x.RewardValue < 0 || (x.RewardType != RewardType.None && x.RewardPercent != 1000000)))
            throw new InvalidOperationException($"Unsupported MPD reward {id}.");
        foreach (var item in reward.Rewards.Where(x => x.RewardType == RewardType.ProfileCardObject))
        {
            if (!GameData.Instance.ProfileCardObjectTable.TryGetValue(item.RewardId, out var profileObject) ||
                profileObject.ObjectType is not (ObjectType.BackGround or ObjectType.Sticker))
                throw new InvalidOperationException($"Unknown MPD profile card reward {item.RewardId}.");
        }
        return reward;
    }
}
