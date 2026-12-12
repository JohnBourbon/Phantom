namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/getbuyproduct")]
public class GetBuyProduct : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetInAppShopBuyProduct req = await ReadData<ReqGetInAppShopBuyProduct>();
        User user = GetUser();
        await WriteDataAsync(new ResGetInAppShopBuyProduct
        {
            Reward = InAppPurchaseHelper.TakePendingReward(user, req.ProductId, req.Token),
            PurchasePointResult = new NetInAppShopPurchasePointAcquireResult(),
        });
    }
}
