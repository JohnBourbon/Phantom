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
        int? interceptType = null, InterceptionClearHistory[]? history = null)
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
            if (interceptType is int type)
                triggers.Add(CreateTrigger(type is 0 or 1
                    ? Trigger.InterceptNormalClearWithCondition
                    : Trigger.InterceptSpecialClearWithCondition));
        }

        JsonDb.SaveInterception(user, attempts with { RewardReceipts = receipts }, tickets, inventory, [.. triggers], history);
        foreach (var trigger in triggers)
            MessengerMessageCreator.OnTriggerAdded(user, trigger, logToConsole: false);

        return rewards;

        TriggerModelNew CreateTrigger(Trigger type) => new()
        {
            UserId = user.ID,
            Type = type,
            Value = 1,
            CreatedAt = timestamp
        };
    }

}
