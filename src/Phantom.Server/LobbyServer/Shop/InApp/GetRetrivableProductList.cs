namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/getreceivableproductlist")]
public class GetRetrivableProductList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        _ = await ReadData<ReqGetInAppShopReceivableProductList>();

        ResGetInAppShopReceivableProductList response = new();
        response.DataList.AddRange(InAppPurchaseHelper.GetPendingPurchases(GetUser()));

        await WriteDataAsync(response);
    }
}
