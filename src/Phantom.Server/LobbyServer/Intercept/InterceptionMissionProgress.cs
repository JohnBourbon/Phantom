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

    public static string FinishKey(IMessage request) =>
        Convert.ToHexString(SHA256.HashData(request.ToByteArray()));

    public static NetInterceptSingleBattleReward[] ReadRewards(InterceptionAttemptState attempts, string key) =>
        attempts.RewardReceipts.TryGetValue(key, out var receipt)
            ? receipt.Select(bytes => NetInterceptSingleBattleReward.Parser.ParseFrom(bytes)).ToArray()
            : [];

    public static NetInterceptSingleBattleReward[] SaveAcceptedClear(User user, InterceptionAttemptState attempts,
        int tickets, int count, string key, Func<User, NetInterceptSingleBattleReward> grantReward, int? interceptType = null)
    {
        // Stage inventory changes until the receipt, tickets and triggers can be saved together.
        User inventory = new()
        {
            Items = user.Items.Select(item => item.CopyForInventoryReward()).ToList(),
            Currency = new(user.Currency)
        };
        var rewards = new NetInterceptSingleBattleReward[count];
        for (int i = 0; i < count; i++)
            rewards[i] = grantReward(inventory);
        var receipts = new Dictionary<string, byte[][]>(attempts.RewardReceipts)
        {
            [key] = rewards.Select(reward => reward.ToByteArray()).ToArray()
        };

        var timestamp = TriggerModelNew.GetStoredTimestamp(DateTime.UtcNow);
        List<TriggerModelNew> triggers = [CreateTrigger(Trigger.InterceptClear)];
        if (interceptType is int type)
            triggers.Add(CreateTrigger(type is 0 or 1
                ? Trigger.InterceptNormalClearWithCondition
                : Trigger.InterceptSpecialClearWithCondition));

        JsonDb.SaveInterception(user, attempts with { RewardReceipts = receipts }, tickets, inventory, [.. triggers]);
        foreach (var trigger in triggers)
            MessengerMessageCreator.OnTriggerAdded(user, trigger, logToConsole: false);

        return rewards;

        TriggerModelNew CreateTrigger(Trigger type) => new()
        {
            UserId = user.ID,
            Type = type,
            Value = count,
            CreatedAt = timestamp
        };
    }

    public static void AddClearProgress(User user, int count, int? interceptType = null, bool metClearCondition = true)
    {
        if (count <= 0)
        {
            return;
        }

        user.AddTrigger(Trigger.InterceptClear, count);

        if (!metClearCondition || interceptType is null)
        {
            return;
        }

        user.AddTrigger(interceptType is 0 or 1
            ? Trigger.InterceptNormalClearWithCondition
            : Trigger.InterceptSpecialClearWithCondition, count);
    }
}
