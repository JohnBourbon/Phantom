using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Shop;

[GameRequest("/shop/trade/productlist")]
public class TradeShopProductList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqTradeShopProductList>();
        User user = GetUser();
        ResTradeShopProductList response;
        lock (user)
        {
            response = new ResTradeShopProductList
            {
                Shop = NormalShopHelper.GetShopData(user, (int)ShopCategoryType.ShopTrade)
            };
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/shop/trade")]
public class TradeShopBuyProduct : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqTradeShopBuyProduct>();
        User user = GetUser();
        ResTradeShopBuyProduct response = new();
        lock (user)
        {
            int quantity = checked((int)req.Count);
            if (quantity <= 0 ||
                !GameData.Instance.ContentsShopProductTable.TryGetValue(req.ShopProductId, out var product) ||
                product.PriceValue <= 0 ||
                product.GoodsValue <= 0)
                throw new BadHttpRequestException("Invalid exchange product or quantity");

            int rewardCount = checked(product.GoodsValue * quantity);
            var request = new NormalShopHelper.PurchaseRequest(product.Id, product.ProductOrder, quantity);
            if (!NormalShopHelper.TryPurchase(user, (int)ShopCategoryType.ShopTrade, [request],
                    out var purchased, out var currencies, out var items))
                throw new BadHttpRequestException("Exchange unavailable or insufficient resources");

            NetRewardData reward = new();
            RewardUtils.AddSingleObject(user, ref reward, product.GoodsId, product.GoodsType, rewardCount);
            response.Reward = reward;
            response.UsedCurrencies.AddRange(currencies);
            response.RemainItems.AddRange(items);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
