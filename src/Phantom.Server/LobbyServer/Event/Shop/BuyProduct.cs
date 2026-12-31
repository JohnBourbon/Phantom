using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Shop;

[GameRequest("/event/shopbuyproduct")]
public class BuyProduct : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // int EventId
        var req = await ReadData<ReqEventShopBuyProduct>();
        ResEventShopBuyProduct response = new();
        User user = GetUser();
        try
        {
            lock (user)
                EventShopHelper.BuyShopProduct(user, ref response, req);
        }
        catch (Exception ex)
        {
            Logging.WriteLine($"Error buying shop product: {ex.Message}", LogType.Error);
            response.Result = EventShopBuyProductResult.Expired;
        }

        await WriteDataAsync(response);
    }
}
