using Phantom.Server.Data;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Intercept;

internal static class InterceptionRewards
{
    public static NetInterceptSingleBattleReward Regular(User inventory, int type, int id, long damage)
    {
        var data = GameData.Instance;
        if (type is 0 or 1)
        {
            var boss = data.InterceptNormal[id];
            return Grant(inventory, damage, boss.ConditionRewardGroup, [boss.PercentConditionRewardGroup],
                academyType: type);
        }

        var special = data.InterceptSpecial[id];
        return Grant(inventory, damage, special.ConditionRewardGroup, [special.PercentConditionRewardGroup],
            academyType: type);
    }

    public static NetInterceptSingleBattleReward Anomalous(User inventory, int id, long damage)
    {
        var boss = GameData.Instance.InterceptAnomalous[id];
        var bonusGroups = (boss.PercentConditionRewardGroups ?? [])
            .Select(group => group.PercentConditionRewardGroup);
        return Grant(inventory, damage, boss.ConditionRewardGroup, bonusGroups,
            boss.UseRewardPriority ? boss.PriorityGrade : null);
    }

    private static NetInterceptSingleBattleReward Grant(User inventory, long damage, int baseGroup,
        IEnumerable<int> bonusGroups, int? priority = null, int? academyType = null)
    {
        var reward = new NetRewardData { PassPoint = new() };
        var bonus = new NetRewardData { PassPoint = new() };
        GrantGroup(inventory, ref reward, baseGroup, damage, priority);
        foreach (int group in bonusGroups)
            GrantGroup(inventory, ref bonus, group, damage, priority);
        if (academyType is int type && damage > 0)
        {
            var academyRewardIds = inventory.GetAcademyRewards(LessonType.Intercept)
                .Where(reward => reward.LessonRewardId == type && reward.LessonRewardValue > 0)
                .Select(reward => reward.LessonRewardValue)
                .Distinct();
            foreach (int rewardId in academyRewardIds)
                GrantReward(inventory, ref bonus, rewardId);
        }
        return new() { Reward = reward, BonusReward = bonus };
    }

    private static void GrantGroup(User inventory, ref NetRewardData result, int group, long damage, int? priority)
    {
        if (group <= 0)
            return;

        var data = GameData.Instance;
        int rewardId = priority is int grade
            ? data.ConditionRewards.Values.FirstOrDefault(row => row.Group == group && row.Priority == grade)?.RewardId ?? 0
            : data.GetConditionReward(group, damage);
        if (rewardId > 0)
            GrantReward(inventory, ref result, rewardId);
    }

    private static void GrantReward(User inventory, ref NetRewardData result, int rewardId)
    {
        var reward = GameData.Instance.GetRewardTableEntry(rewardId) ??
            throw new InvalidDataException($"Missing interception reward {rewardId}");
        if (reward.UserExp != 0 || reward.CharacterExp != 0)
            throw new InvalidDataException($"Unsupported experience reward in interception reward {rewardId}");

        foreach (var item in reward.Rewards ?? [])
        {
            if (item.RewardPercent > Random.Shared.Next(1_000_000))
                GrantItem(inventory, ref result, item.RewardType, item.RewardId, item.RewardValue);
        }
    }

    private static void GrantItem(User inventory, ref NetRewardData result, RewardType type, int id, int count)
    {
        if (type == RewardType.ItemRandomBox)
        {
            var data = GameData.Instance;
            var box = data.ConsumableItems.GetValueOrDefault(id) ?? throw new InvalidDataException($"Missing interception box {id}");
            if (box.ItemSubType != ItemSubType.ItemRandomBoxList)
            {
                GrantItem(inventory, ref result, RewardType.Item, id, count);
                return;
            }

            var entries = data.RandomItem.Values.Where(item => item.GroupId == box.UseId && item.Ratio > 0).ToArray();
            for (int i = 0; i < count; i++)
            {
                var item = Rng.PickWeightedItem(entries);
                int amount = (int)Random.Shared.NextInt64(item.RewardValueMin, (long)item.RewardValueMax + 1);
                GrantInventoryItem(inventory, ref result, item.RewardType, item.RewardId, amount);
            }
            return;
        }

        GrantInventoryItem(inventory, ref result, type, id, count);
    }

    private static void GrantInventoryItem(User inventory, ref NetRewardData result, RewardType type, int id, int count)
    {
        if (type is RewardType.None || count <= 0)
            return;
        if (type is not (RewardType.Item or RewardType.Currency) &&
            !type.ToString().StartsWith("Equipment", StringComparison.Ordinal))
            throw new InvalidDataException($"Unsupported interception reward type {type}");
        RewardUtils.AddSingleObject(inventory, ref result, id, type, count);
    }
}
