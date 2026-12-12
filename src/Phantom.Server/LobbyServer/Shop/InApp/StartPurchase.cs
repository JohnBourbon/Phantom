namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/startpurchase")]
public class StartPurchase : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqStartPurchase req = await ReadData<ReqStartPurchase>();
        User user = GetUser();
        string? transactionId = InAppPurchaseHelper.SimulatePurchase(user, req.ProductId, req.ExtraData);

        var response = new ResStartPurchase
        {
            Result = transactionId != null ? StartPurchaseResult.Ok : StartPurchaseResult.PayChannelNotAvailable,
            TransactionId = transactionId ?? string.Empty,
        };
        await WriteDataAsync(response);
    }
}
