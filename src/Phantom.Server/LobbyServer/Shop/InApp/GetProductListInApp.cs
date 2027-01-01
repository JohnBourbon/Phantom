using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/getdata")]
public class GetProductList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        _ = await ReadData<ReqGetInAppShopData>();

        ResGetInAppShopData response = new();
        var now = DateTime.UtcNow;
        var user = GetUser(UserId);
        var registration = user == null ? null : NewbiePackages.Registration(user, GameContext);
        // CostumeShop's manager (currently 40005) is marked IsHideIfNotValid
        // in the static data. That flag means "hide when there are no valid
        // products", not "never advertise this manager". The client needs the
        // manager id to load CostumeShopTable rows, so keep it when at least
        // one active costume belongs to its PackageShopId/ShopGroupId.
        var activeCostumeShopGroups = GameData.Instance.CostumeShopTable.Values
            .Where(x => x.IsActive)
            .Where(x => x.StartDate == default || x.EndDate == default ||
                        (x.StartDate <= now && now <= x.EndDate))
            .Select(x => x.ShopGroupId)
            .ToHashSet();

        var activePackageShopGroups = GameData.Instance.PackageListTable.Values
            .Where(x => x.IsActive && GameData.Instance.PackageShopTable.ContainsKey(x.ProductId))
            .Select(x => x.PackageShopId)
            .ToHashSet();
        var stepUpGroups = GameData.Instance.StepUpPackageListTable.Values
            .Select(x => x.StepupGroupId).ToHashSet();
        var activeStepUpShops = GameData.Instance.StepUpPackageShopTable.Values
            .Where(x => stepUpGroups.Contains(x.StepupGroupId))
            .Select(x => x.PackageShopId).ToHashSet();

        var activeManagers = GameData.Instance.InAppShopManagerTable.Values
            .Where(x => !x.IsHideIfNotValid ||
                        (x.ShopCategory == InAppShopCategory.CostumeShop &&
                         activeCostumeShopGroups.Contains(x.PackageShopId)) ||
                        ((x.ShopCategory is InAppShopCategory.TimeLimitPackageShop or InAppShopCategory.RenewPackageShop) &&
                         activePackageShopGroups.Contains(x.PackageShopId)) ||
                        (x.ShopCategory == InAppShopCategory.StepUpPackageShop &&
                         activeStepUpShops.Contains(x.PackageShopId)) ||
                        (x.ShopCategory == InAppShopCategory.CustomPackageShop &&
                         GameData.Instance.CustomPackageShopTable.Values.Any(offer => offer.CustomShopId == x.PackageShopId)) ||
                        (x.ShopCategory == InAppShopCategory.CampaignPackageShop &&
                         GameData.Instance.CampaignPackageShopTable.ContainsKey(x.Id)) ||
                        x.ShopCategory == InAppShopCategory.NewbiePackageShop)
            .Where(x => x.ShopCategory == InAppShopCategory.NewbiePackageShop || InAppPurchaseHelper.IsShopOpen(x, now))
            .OrderBy(x => x.Id)
            .ToList();

        foreach (var manager in activeManagers)
        {
            var end = manager.EndDate == default ? now.Date.AddDays(2) : manager.EndDate;
            if (manager.ShopCategory == InAppShopCategory.NewbiePackageShop)
            {
                if (user == null || NewbiePackages.GetShopEnd(user, registration, manager, now) is not { } newbieEnd)
                    continue;
                end = newbieEnd;
            }

            response.InAppShopDataList.Add(new NetInAppShopData
            {
                Id = manager.Id,
                StartDate = manager.StartDate == default ? now.Date.Ticks : manager.StartDate.Ticks,
                EndDate = end.Ticks,
            });
        }

        if (response.InAppShopDataList.Count == 0)
        {
            response.InAppShopDataList.Add(new NetInAppShopData
            {
                Id = 10001,
                StartDate = now.Date.Ticks,
                EndDate = now.Date.AddDays(2).Ticks,
            });
        }

        if (user != null)
            response.BuyDataList.AddRange(InAppPurchaseHelper.GetPackageBuyData(user, now));
        await WriteDataAsync(response);
    }
}
