using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Utils;
using Google.Protobuf;
using System.Security.Cryptography;

namespace Phantom.Server.LobbyServer.Intercept;

internal static class InterceptionMissionProgress
{
    public static string NormalBossKey(int type, int id) => $"{(type is 0 or 1 ? 1 : 2)}:{id}";

    // A new request can select the same boss and attempt count as an earlier one.
    public static string QuickClearKey(string mode, string? packetNonce) =>
        packetNonce is null ? $"quick:{mode}:local:{Guid.NewGuid():N}" : $"quick:{mode}:packet:{packetNonce}";

    public static string FinishKey(IMessage request) =>
        Convert.ToHexString(SHA256.HashData(request.ToByteArray()));

    public static NetInterceptSingleBattleReward[] ReadRewards(InterceptionAttemptState attempts, string key) =>
        attempts.RewardReceipts.TryGetValue(key, out var receipt)
            ? receipt.Select(bytes => NetInterceptSingleBattleReward.Parser.ParseFrom(bytes)).ToArray()
            : [];

    public static NetInterceptSingleBattleReward[] SaveAcceptedClear(User user, InterceptionAttemptState attempts,
        int tickets, int count, string key, Func<User, NetInterceptSingleBattleReward> grantReward,
        (InterceptType Type, int BossId, long Damage) battle, InterceptionClearHistory[]? history = null)
    {
        // Stage inventory changes until the receipt, tickets and triggers can be saved together.
        User inventory = new()
        {
            Items = user.Items.Select(item => item.CopyForInventoryReward()).ToList(),
            Currency = new(user.Currency),
            CompletedTacticAcademyLessons = [.. user.CompletedTacticAcademyLessons]
        };
        var rewards = new NetInterceptSingleBattleReward[count];
        for (int i = 0; i < count; i++)
            rewards[i] = grantReward(inventory);
        var receipts = new Dictionary<string, byte[][]>(attempts.RewardReceipts)
        {
            [key] = rewards.Select(reward => reward.ToByteArray()).ToArray()
        };

        var timestamp = TriggerModelNew.GetStoredTimestamp(DateTime.UtcNow);
        List<TriggerModelNew> triggers = [];
        // The Mission Pass and other clear objectives use InterceptStart in the catalog.
        // Emit it at settlement so manual and quick clears each count once per attempt.
        for (int i = 0; i < rewards.Length; i++)
        {
            triggers.Add(CreateTrigger(Trigger.InterceptStart));
            triggers.Add(CreateTrigger(Trigger.InterceptClear));
        }

        // The Diary asks for the achieved reward step in S or EX, including harder modes.
        if (battle.Damage > 0 && battle.Type != InterceptType.InterceptNormalLevel1)
        {
            int step = GetRewardStep(battle.Type, battle.BossId, battle.Damage);
            if (step > 0)
            {
                using var context = GameContext.CreateNew();
                RecordBestStep(context, Trigger.InterceptNormalClearWithCondition, step);
                if (battle.Type is InterceptType.InterceptSpecial or InterceptType.InterceptAnomalous)
                    RecordBestStep(context, Trigger.InterceptSpecialClearWithCondition, step);
            }
        }

        JsonDb.SaveInterception(user, attempts with { RewardReceipts = receipts }, tickets, inventory, [.. triggers], history);
        foreach (var trigger in triggers)
            MessengerMessageCreator.OnTriggerAdded(user, trigger, logToConsole: false);

        return rewards;

        void RecordBestStep(GameContext context, Trigger type, int step)
        {
            if (!context.Triggers.Any(trigger => trigger.UserId == user.ID && trigger.Type == type &&
                    trigger.ConditionId == 0 && trigger.Value >= step))
                triggers.Add(CreateTrigger(type, step));
        }

        TriggerModelNew CreateTrigger(Trigger type, int value = 1) => new()
        {
            UserId = user.ID,
            Type = type,
            Value = value,
            CreatedAt = timestamp
        };
    }

    internal static int GetRewardStep(InterceptType type, int bossId, long damage)
    {
        var data = GameData.Instance;
        int group = type switch
        {
            InterceptType.InterceptAnomalous => data.InterceptAnomalous[bossId].ConditionRewardGroup,
            InterceptType.InterceptSpecial => data.InterceptSpecial[bossId].ConditionRewardGroup,
            _ => data.InterceptNormal[bossId].ConditionRewardGroup
        };
        return data.ConditionRewards.Values.Where(row => row.Group == group && row.ValueMin <= damage)
            .Select(row => row.ValueMin).Distinct().Count();
    }
}
