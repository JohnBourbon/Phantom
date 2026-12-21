using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using System.Security.Cryptography;

namespace Phantom.Server.LobbyServer.Event.StoryEvent;

internal static class EventBattle
{
    internal static bool Resolve(int eventId, int stageId, out EventDungeonStageRecord stage,
        out EventDungeonDifficultRecord difficulty, out EventDungeonSpotBattleRecord battle)
    {
        var data = GameData.Instance;
        stage = null!;
        difficulty = null!;
        battle = null!;
        if (!data.EventDungeonStageTable.TryGetValue(stageId, out stage!) ||
            stage.StageContentsType != EventDungeonContentsType.SpotBattle)
            return false;
        var dungeonIds = data.EventStoryTable.Values.Where(story => story.EventId == eventId)
            .SelectMany(story => new[] { story.DungeonId1, story.DungeonId2 }).ToHashSet();
        var groups = data.EventDungeonTable.Values.Where(x => dungeonIds.Contains(x.Id))
            .Select(x => x.DifficultGroup).ToHashSet();
        int stageGroup = stage.Group;
        difficulty = data.EventDungeonDifficultTable.Values.FirstOrDefault(x =>
            groups.Contains(x.Group) && x.StageGroup == stageGroup)!;
        return difficulty != null && data.EventDungeonSpotBattleTable.TryGetValue(stage.StageId, out battle!);
    }

    private static bool HasCleared(EventData state, EventDungeonStageRecord stage)
    {
        if (state.ClearedStages.Contains(stage.Id) || state.LastStage == stage.Id)
            return true;

        // The client shows all earlier stages in the same sequence as cleared.
        // Older saves can have only the latest clear for that sequence.
        var stages = GameData.Instance.EventDungeonStageTable;
        return state.ClearedStages.Append(state.LastStage).Any(id =>
            stages.TryGetValue(id, out var cleared) && cleared.Group == stage.Group && cleared.Step > stage.Step);
    }

    internal static bool Enter(User user, int eventId, int stageId, int team)
    {
        lock (user)
        {
            if (team <= 0 || !Resolve(eventId, stageId, out var stage, out var difficulty, out var battle))
                return false;
            EventStoryHelper.GetTicket(user, eventId);
            var state = user.EventInfo[eventId];
            if (!Open(user, state, difficulty.OpenConditionType, difficulty.OpenConditionValue) ||
                battle.OpenConditionList.Any(x => !Open(user, state, x.OpenConditionType, x.OpenConditionValue)) ||
                (!stage.IsRepeatClear && HasCleared(state, stage)))
                return false;
            int cost = Math.Max(0, battle.TicketItemCount);
            if (EventStoryHelper.GetTicket(user, eventId) < cost)
                return false;
            state.ActiveStage = stageId;
            state.ActiveTeam = team;
            state.ActiveDay = user.GetDateDay();
            state.CompletedBattleResponses.Clear();
            JsonDb.Save();
            return true;
        }
    }

    private static bool Open(User user, EventData state, EventDungeonOpenCondition type, int value) =>
        type switch
        {
            EventDungeonOpenCondition.None => true,
            EventDungeonOpenCondition.EventDungeonStageClear => state.ClearedStages.Contains(value),
            // Availability dates are supplied by the event schedule.
            EventDungeonOpenCondition.EventDay => state.StartedAt > 0 &&
                (DateTime.UtcNow.AddHours(-JsonDb.Instance.ResetHourUtcTime).Date -
                    new DateTime(state.StartedAt, DateTimeKind.Utc).AddHours(-JsonDb.Instance.ResetHourUtcTime).Date).Days + 1 >= value,
            _ => false
        };

    internal static T? Complete<T>(User user, int eventId, int stageId, int team, int result,
        int count, bool fast, IMessage request, Func<NetRewardData, NetRewardData, NetRewardData, int, T> make,
        string? packetNonce = null, bool rejectInvalidClear = false)
        where T : class, IMessage<T>, new()
    {
        lock (user)
        {
            var empty = new NetRewardData();
            T? Reject(int remaining) => rejectInvalidClear ? null : make(empty, empty, empty, remaining);
            if (count <= 0 || count > 1000 || !Resolve(eventId, stageId, out var stage,
                out var difficulty, out var battle))
                return Reject(0);
            int remaining = EventStoryHelper.GetTicket(user, eventId);
            var state = user.EventInfo[eventId];
            string key = request.Descriptor.FullName + ":" + Convert.ToHexString(SHA256.HashData(request.ToByteArray()));
            int day = user.GetDateDay();
            if (fast && state.FastClearReceiptDay != day)
            {
                state.FastClearReceiptDay = day;
                state.FastClearReceipts.Clear();
            }
            var receipts = fast ? state.FastClearReceipts : state.CompletedBattleResponses;
            if (fast)
                key = request.Descriptor.FullName + ":" + packetNonce;
            if ((fast ? packetNonce != null : state.ActiveDay == day) && receipts.TryGetValue(key, out var saved))
            {
                var replay = new T();
                replay.MergeFrom(Convert.FromBase64String(saved));
                return replay;
            }
            bool alreadyCleared = HasCleared(state, stage);
            if (fast)
            {
                bool quickBattleEnabled = battle.IsUseQuickBattle || battle.QuickBattleType != QuickBattleType.None;
                if (team <= 0 || !stage.IsRepeatClear || !quickBattleEnabled || !alreadyCleared ||
                    (battle.QuickBattleTryMaxCount > 0 && count > battle.QuickBattleTryMaxCount))
                {
                    Logging.WriteLine($"Event {eventId} stage {stageId}: fast clear rejected, repeat={stage.IsRepeatClear}, quick={quickBattleEnabled}, cleared={alreadyCleared}, count={count}, limit={battle.QuickBattleTryMaxCount}.", LogType.Debug);
                    return Reject(remaining);
                }
            }
            else if (count != 1 || state.ActiveStage != stageId || state.ActiveTeam != team ||
                state.ActiveDay != user.GetDateDay())
                return make(empty, empty, empty, remaining);

            if (!fast)
                state.ActiveStage = 0;
            if (result != 1)
            {
                JsonDb.Save();
                return make(empty, empty, empty, remaining);
            }
            int cost = checked(Math.Max(0, battle.TicketItemCount) * count);
            if (remaining < cost)
                return Reject(remaining);
            bool first = !alreadyCleared;
            int[] ids = first ? [battle.FirstClearRewardId, battle.ClearRewardId] : [battle.ClearRewardId];
            if ((rejectInvalidClear && battle.ClearRewardId <= 0) ||
                ids.Any(id => id > 0 && GameData.Instance.GetRewardTableEntry(id) == null))
            {
                Logging.WriteLine($"Event {eventId} stage {stageId}: clear reward configuration is missing (clear reward {battle.ClearRewardId}).", LogType.Warning);
                return Reject(remaining);
            }
            if (cost > 0)
                remaining = EventStoryHelper.SubtractTicket(user, eventId, cost);
            var reward = new NetRewardData();
            var firstReward = new NetRewardData();
            if (first && battle.FirstClearRewardId > 0)
                firstReward = RewardUtils.RegisterRewardsForUser(user, battle.FirstClearRewardId);
            if (battle.ClearRewardId > 0)
                for (int i = 0; i < count; i++)
                    reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, battle.ClearRewardId));
            var bonus = new NetRewardData();
            // Bonus reward uses the same configured dungeon as the selected difficulty.
            var dungeon = GameData.Instance.EventDungeonTable.Values.First(x => x.DifficultGroup == difficulty.Group);
            if (dungeon.BonusRewardId > 0 && GameData.Instance.GetRewardTableEntry(dungeon.BonusRewardId) != null)
                for (int i = 0; i < count; i++)
                    bonus.MergeFrom(RewardUtils.RegisterRewardsForUser(user, dungeon.BonusRewardId));
            if (!state.ClearedStages.Contains(stageId))
                state.ClearedStages.Add(stageId);
            state.LastStage = Math.Max(state.LastStage, stageId);
            state.Diff = difficulty.Id;
            user.AddTrigger(Trigger.EventStageClear, count, stageId);
            user.AddTrigger(Trigger.EventDungeonStageClear, count, eventId);
            foreach (var item in bonus.Item)
                user.AddTrigger(Trigger.ObtainEventCurrencyMaterial, item.Count, item.Tid);
            T response = make(reward, bonus, firstReward, remaining);
            if (!fast || packetNonce != null)
                receipts[key] = Convert.ToBase64String(response.ToByteArray());
            JsonDb.Save();
            return response;
        }
    }
}
