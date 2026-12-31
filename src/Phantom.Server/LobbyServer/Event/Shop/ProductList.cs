using Phantom.Server.Data;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Shop;

[GameRequest("/event/shopproductlist")]
public class ProductList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // int EventId
        var req = await ReadData<ReqEventShopProductList>();
        ResEventShopProductList response = new();
        User user = GetUser();

        try
        {
            NetEventShopProductData eventShop;
            lock (user)
                eventShop = EventShopHelper.InitShopData(user, req.EventId);
            if (eventShop.ShopTid > 0)
                response.Shops.Add(eventShop);

            // Initialize ShopNormal's ShopCategoryData to prevent client errors.
            if (!GameData.Instance.ShopTable.Values.Any(s => (int)s.ShopCategory == 1))
            {
                response.Shops.Add(new NetEventShopProductData
                {
                    ShopTid = 1,
                    ShopCategory = 1,
                });
            }
        }
        catch (Exception ex)
        {
            Logging.WriteLine($"Get EventShopProductList Error: {ex.Message}", LogType.Error);
        }

        await WriteDataAsync(response);
    }
}
