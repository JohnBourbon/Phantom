using Microsoft.AspNetCore.Http.Extensions;

namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/jupiter/buyproduct")]
public class BuyJupiterProduct : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqBuyJupiterProduct req = await ReadData<ReqBuyJupiterProduct>();
        User user = GetUser();
        var request = ctx!.Request;
        string? referenceId = InAppPurchaseHelper.SimulatePurchase(user, req.ProductId, req.ExtraData);

        await WriteDataAsync(new ResBuyJupiterProduct
        {
            ReferenceId = referenceId ?? string.Empty,
            RedirectUrl = referenceId == null ? string.Empty :
                UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase, "/cash-shop/complete"),
        });
    }
}
