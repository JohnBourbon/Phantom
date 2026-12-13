namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/getmonthlysubscriptionreward")]
public class GetMonthlySubscriptionReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        _ = await ReadData<ReqGetMonthlySubscriptionReward>();
        await WriteDataAsync(InAppPurchaseHelper.ClaimSubscriptionRewards(GetUser()));
    }
}
