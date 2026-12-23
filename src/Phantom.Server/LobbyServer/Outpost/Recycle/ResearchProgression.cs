using Phantom.Server.Data;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost.Recycle;

internal static class ResearchProgression
{
    internal const int GeneralResearchId = 1001;

    private static bool IsRoomUnlocked(User user) =>
        GameData.Instance.ContentsOpenTable.TryGetValue(ContentsOpen.ContentsOpenRecycleRoom, out var room) &&
        room.OpenCondition.All(condition => condition.OpenConditionType switch
        {
            ContentsOpenCondition.None => true,
            ContentsOpenCondition.StageClear => user.IsStageCompleted(condition.OpenConditionValue),
            _ => false
        });

    private static bool MeetsResearchRequirement(User user, RecycleResearchStatRecord research) =>
        research.UnlockConditionId <= 0 ||
        (user.ResearchProgress.TryGetValue(research.UnlockConditionId, out var prerequisite) &&
         prerequisite.Level >= research.UnlockLevel);

    internal static bool PayUnlockCost(User user, RecycleResearchStatRecord research) =>
        research.UnlockCurrencyValue == 0 ||
            (research.UnlockCurrencyValue > 0 &&
             user.SubtractCurrency(research.UnlockCurrencyId, research.UnlockCurrencyValue));

    internal static string? CheckResearchAccess(User user, RecycleResearchStatRecord research)
    {
        if (!IsRoomUnlocked(user))
            return "The Recycling Room campaign requirement is not met.";
        if (!MeetsResearchRequirement(user, research))
            return $"Research {research.Id} requires research {research.UnlockConditionId} level {research.UnlockLevel}.";
        return null;
    }

    internal static void Reject(HttpContext context, string reason)
    {
        Logging.WriteLine($"[recycling-room] {reason}", LogType.Info);
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
    }

    internal static DbItemData? TryLevelUp(User user, RecycleResearchStatRecord research,
        RecycleRoomResearchProgress progress, out string failure, DbItemData? requiredStack = null,
        Dictionary<long, DbItemData>? updatedItems = null)
    {
        failure = string.Empty;
        int targetLevel = progress.Level + 1;
        // The row for level 1 is the starting state. Each upgrade uses its destination row.
        var cost = GameData.Instance.RecycleResearchLevels.Values.FirstOrDefault(row =>
            row.RecycleType == research.RecycleType && row.RecycleSubType == research.RecycleSubType &&
            row.RecycleLevel == targetLevel);
        if (cost == null || cost.ItemId <= 0 || cost.ItemValue <= 0)
        {
            failure = $"Research {research.Id} level {targetLevel}: no configured upgrade.";
            return null;
        }

        // Before amplification, the requirement uses the fifth highest owned Nikke.
        int synchroLevel = user.SynchroDeviceUpgraded || user.Characters.Count >= 5
            ? user.GetSynchroLevel()
            : 1;
        if (synchroLevel < cost.LimitSynchroLevel)
        {
            failure = $"Research {research.Id} level {targetLevel}: Synchro {synchroLevel}, requires {cost.LimitSynchroLevel}.";
            return null;
        }

        if (requiredStack != null && requiredStack.ItemType != cost.ItemId)
        {
            failure = $"Research {research.Id} level {targetLevel}: material changes at this level.";
            return null;
        }

        var stacks = user.Items.Where(entry => entry.ItemType == cost.ItemId && entry.Csn == 0 && entry.Count >= 0).ToList();
        long available = stacks.Sum(entry => (long)entry.Count);
        long remaining = available - cost.ItemValue;
        if (stacks.Count == 0 || remaining < 0 || remaining > int.MaxValue)
        {
            failure = $"Research {research.Id} level {targetLevel}: item {cost.ItemId}, available {available}, cost {cost.ItemValue}.";
            return null;
        }

        // The General Research response carries one item update. Keep the first inventory ISN
        // and report the remaining quantity across all stacks of this material.
        var item = stacks[0];
        item.Count = (int)remaining;
        foreach (var extra in stacks.Skip(1))
        {
            if (updatedItems != null)
            {
                extra.Count = 0;
                updatedItems[extra.Isn] = extra;
            }
            user.Items.Remove(extra);
        }

        progress.Level = targetLevel;
        UpdateStats(research, progress);
        return item;
    }

    internal static void UpdateStats(RecycleResearchStatRecord research, RecycleRoomResearchProgress progress)
    {
        progress.Attack = research.Attack * progress.Level;
        progress.Defense = research.Defence * progress.Level;
        progress.Hp = research.Hp * progress.Level;
    }
}
