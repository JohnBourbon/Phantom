namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/getfreepackage")]
public class GetFreePackage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetFreePackage>();
        await WriteDataAsync(new ResGetFreePackage
        {
            Reward = InAppPurchaseHelper.ClaimFreePackage(GetUser(), request),
        });
    }
}
