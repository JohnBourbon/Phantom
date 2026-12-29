using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/usetimereward")]
public class UseTimeReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqUseTimeReward req = await ReadData<ReqUseTimeReward>();
        User user = GetUser();
        NetRewardData reward = new();
        lock (user)
        {
            var timeReward = user.Items.FirstOrDefault(item => item.Isn == req.Isn);
            if (timeReward == null || req.Count <= 0 || req.Count > timeReward.Count)
                throw new BadHttpRequestException("Invalid Outpost case or quantity.");

            if (!GameData.Instance.ConsumableItems.TryGetValue(timeReward.ItemType, out var itemData) ||
                itemData.UseType != ItemUseType.CurrencyTimeReward || itemData.UseValue <= 0)
                throw new BadHttpRequestException("Invalid Outpost case reward.");

            CurrencyType currency = itemData.UseId switch
            {
                1 => CurrencyType.Gold,
                2 => CurrencyType.CharacterExp,
                4 => CurrencyType.CharacterExp2,
                _ => throw new BadHttpRequestException("Unsupported Outpost case currency.")
            };
            long amount = NetUtils.GetOutpostCaseRewardAmount(user, currency, itemData.UseValue);
            long total = checked(amount * req.Count);

            timeReward.Count -= req.Count;
            if (timeReward.Count == 0)
                user.Items.Remove(timeReward);

            RewardUtils.AddSingleCurrencyObject(user, ref reward, currency, total);
            reward.UserItems.Add(NetUtils.UserItemDataToNet(timeReward));
            JsonDb.Save();
        }

        await WriteDataAsync(new ResUseTimeReward { Reward = reward });
    }
}
