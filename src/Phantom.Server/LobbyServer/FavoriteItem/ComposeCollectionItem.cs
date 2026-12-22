using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.FavoriteItem;

[GameRequest("/favoriteitem/compose")]
public class ComposeCollectionItem : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqComposeCollectionItem>();
        var user = GetUser();
        NetRewardData reward;

        lock (user)
        {
            reward = Compose(user, request.FavoriteItemId, GameData.Instance);
            JsonDb.Save();
        }

        await WriteDataAsync(new ResComposeCollectionItem { Reward = reward });
    }

    internal static NetRewardData Compose(User user, IReadOnlyCollection<long> itemIds, GameData data)
    {
        var ids = itemIds.ToHashSet();
        if (ids.Count == 0 || ids.Count != itemIds.Count)
            throw new BadHttpRequestException("Select distinct collection items.");

        var materials = user.FavoriteItems.Where(item => ids.Contains(item.FavoriteItemId)).ToArray();
        if (materials.Length != ids.Count || materials.Any(item => item.Csn != 0))
            throw new BadHttpRequestException("Only owned, unequipped collection items can be combined.");

        var records = materials.Select(item => data.FavoriteItemTable.GetValueOrDefault(item.Tid)).ToArray();
        var rarity = records[0]?.FavoriteRare;
        if (rarity is not (FavoriteItemRare.R or FavoriteItemRare.SR) ||
            records.Any(record => record?.FavoriteType != FavoriteItemType.Collection || record.FavoriteRare != rarity))
            throw new BadHttpRequestException("Combine collection items of the same rarity.");

        string recipe = $"FavoriteItem{rarity}Compose";
        int count = GetRecipeValue(data, recipe + "NeedCount");
        if (ids.Count != count)
            throw new BadHttpRequestException($"This recipe requires {count} collection items.");

        int rewardId = GetRecipeValue(data, recipe + "Reward");
        var entries = data.GetRewardTableEntry(rewardId)?.Rewards;
        if (entries is not [{ RewardType: RewardType.ItemRandomBox, RewardValue: 1 } entry] ||
            !data.ConsumableItems.TryGetValue(entry.RewardId, out var box) ||
            box.ItemSubType != ItemSubType.ItemRandomBoxList || box.UseType != ItemUseType.ItemRandomBox)
            throw new InvalidDataException($"Invalid collection item composition reward {rewardId}.");

        var outcomes = data.RandomItem.Values.Where(row => row.GroupId == box.UseId && row.Ratio > 0).ToArray();
        if (outcomes.Length == 0)
            throw new InvalidDataException($"Missing collection item composition outcomes for {box.UseId}.");

        var outcome = Rng.PickWeightedItem(outcomes);
        if (outcome.RewardType is not (RewardType.Item or RewardType.FavoriteItem) ||
            outcome.RewardValueMin <= 0 || outcome.RewardValueMax < outcome.RewardValueMin)
            throw new InvalidDataException($"Invalid collection item composition outcome {outcome.Id}.");

        int amount = (int)Random.Shared.NextInt64(outcome.RewardValueMin, (long)outcome.RewardValueMax + 1);
        var reward = new NetRewardData { PassPoint = new() };
        RewardUtils.AddSingleObject(user, ref reward, outcome.RewardId, outcome.RewardType, amount);
        foreach (var material in materials)
            user.FavoriteItems.Remove(material);
        return reward;
    }

    private static int GetRecipeValue(GameData data, string key)
    {
        if (!int.TryParse(data.ConfigGameTable.GetValueOrDefault(key)?.Value, out int value) || value <= 0)
            throw new InvalidDataException($"Missing or invalid game configuration: {key}.");
        return value;
    }
}
