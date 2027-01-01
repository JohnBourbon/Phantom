using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Shop.InApp;

[GameRequest("/inappshop/custompackage/getsetupdata")]
public class GetCharacterAttractiveList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetCustomPackageSetupData req = await ReadData<ReqGetCustomPackageSetupData>();

        ResGetCustomPackageSetupData response = new();

        var user = GetUser();
        var manager = GameData.Instance.InAppShopManagerTable.GetValueOrDefault(req.InAppShopId);
        if (manager is { ShopCategory: InAppShopCategory.CustomPackageShop } &&
            InAppPurchaseHelper.IsShopOpen(manager, DateTime.UtcNow))
        {
            lock (user)
                foreach (var offer in GameData.Instance.CustomPackageShopTable.Values.Where(x => x.CustomShopId == manager.PackageShopId))
                {
                    var setup = new NetCustomPackageSetupData { CustomPackageShopTid = offer.Id };
                    if (user.CashShopCustomChoices.TryGetValue(offer.Id, out var choices))
                        setup.SlotList.AddRange(choices);
                    response.DataList.Add(setup);
                }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/inappshop/custompackage/setslot")]
public sealed class SetCustomPackageSlots : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetCustomPackageSlot>();
        var user = GetUser();
        lock (user)
        {
            foreach (var setup in request.DataList)
                if (!GameData.Instance.CustomPackageShopTable.TryGetValue(setup.CustomPackageShopTid, out var offer) ||
                    !InAppPurchaseHelper.IsPackageShopOpen(InAppShopCategory.CustomPackageShop, offer.CustomShopId, DateTime.UtcNow) ||
                    setup.SlotList.Count > offer.CustomGroupCount ||
                    !InAppPurchaseHelper.TryGetCustomChoices(offer, setup.SlotList, out _, requireComplete: false))
                    throw new BadHttpRequestException("Invalid custom package selection.");

            foreach (var setup in request.DataList)
                user.CashShopCustomChoices[setup.CustomPackageShopTid] = setup.SlotList.ToList();
            JsonDb.Save();
        }
        await WriteDataAsync(new ResSetCustomPackageSlot());
    }
}
