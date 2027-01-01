using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Shop.InApp;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Shop.PackageShop;

[GameRequest("/packageshop/campaign/get")]
public class PackageShopGetCampaignPackage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        _ = await ReadData<ReqGetCampaignPackage>();
        var user = GetUser();
        var response = new ResGetCampaignPackage();
        lock (user)
        {
            var data = GameData.Instance;
            foreach (var id in user.CashShopCampaignClaims)
                if (data.CampaignPackageGroupTable.TryGetValue(id, out var row))
                    response.AlreadyRewards.Add(new NetCampaignPackageReward
                    {
                        PackageShopId = row.PackageGroupId,
                        PackageGroupTableId = id
                    });
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/packageshop/campaign/obtain")]
public sealed class ObtainCampaignPackage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqObtainCampaignPackage>();
        var user = GetUser();
        var reward = new NetRewardData();
        var data = GameData.Instance;
        var package = data.CampaignPackageShopTable.Values.FirstOrDefault(x => x.PackageGroupId == request.PackageGroupId);
        if (package != null && InAppPurchaseHelper.IsCampaignPackageOpen(package.Id, DateTime.UtcNow))
        {
            var chapters = GameContext.Triggers
                .Where(x => x.UserId == user.ID && x.Type == Trigger.ChapterClear)
                .Select(x => x.ConditionId).ToHashSet();
            lock (user)
            {
                foreach (int id in request.ObtainIds)
                {
                    if (!data.CampaignPackageGroupTable.TryGetValue(id, out var row) ||
                        row.PackageGroupId != package.PackageGroupId || row.Trigger != Trigger.ChapterClear ||
                        !chapters.Contains(row.TriggerConditionId) ||
                        (row.RewardType != CampaignPackageRewardType.Free &&
                         (row.RewardType != CampaignPackageRewardType.ChapterClear ||
                          !user.CashShopPackagePurchases.ContainsKey(package.Id))) ||
                        !user.CashShopCampaignClaims.Add(id))
                        continue;

                    RewardUtils.AddSingleObject(user, ref reward, row.ProductId, row.ProductType, row.ProductValue);
                }
                JsonDb.Save();
            }
        }
        await WriteDataAsync(new ResObtainCampaignPackage { Reward = reward });
    }
}

[GameRequest("/packageshop/campaign/obtainpurchasereward")]
public sealed class ObtainCampaignPurchaseReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqObtainPurchaseRewardCampaignPackage>();
        var user = GetUser();
        var reward = new NetRewardData();
        lock (user)
        {
            var data = GameData.Instance;
            if (user.CashShopPackagePurchases.ContainsKey(request.PackageId) &&
                data.CampaignPackageShopTable.TryGetValue(request.PackageId, out var package))
            {
                foreach (var row in data.CampaignPackageGroupTable.Values.Where(x =>
                             x.PackageGroupId == package.PackageGroupId && x.RewardType == CampaignPackageRewardType.Purchase))
                    if (user.CashShopCampaignClaims.Add(row.Id))
                        RewardUtils.AddSingleObject(user, ref reward, row.ProductId, row.ProductType, row.ProductValue);
                JsonDb.Save();
            }
        }
        await WriteDataAsync(new ResObtainPurchaseRewardCampaignPackage { Reward = reward });
    }
}
