namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/jupiter/getorderdetail")]
public class GetJupiterOrderDetail : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetJupiterOrderDetail>();
        await WriteDataAsync(InAppPurchaseHelper.GetSimulatedOrderDetail(GetUser(), request.ReferenceId));
    }
}
