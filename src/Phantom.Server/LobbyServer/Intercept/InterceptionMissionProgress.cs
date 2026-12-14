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

    public static void SaveAcceptedClear(User user, InterceptionAttemptState attempts, int tickets,
        int count, int? interceptType = null)
    {
        var timestamp = TriggerModelNew.GetStoredTimestamp(DateTime.UtcNow);
        List<TriggerModelNew> triggers = [CreateTrigger(Trigger.InterceptClear)];
        if (interceptType is int type)
            triggers.Add(CreateTrigger(type is 0 or 1
                ? Trigger.InterceptNormalClearWithCondition
                : Trigger.InterceptSpecialClearWithCondition));

        JsonDb.SaveInterception(user, attempts, tickets, [.. triggers]);
        foreach (var trigger in triggers)
            MessengerMessageCreator.OnTriggerAdded(user, trigger, logToConsole: false);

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
