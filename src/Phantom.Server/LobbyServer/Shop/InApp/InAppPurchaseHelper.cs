using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Shop.InApp;

internal static class InAppPurchaseHelper
{
    public static string? SimulatePurchase(User user, string productId, NetStartPurchaseExtraData? extraData)
    {
        if (!GameConfig.Root.EnablePurchaseSimulation)
            return null;

        var midas = FindMidasProduct(productId);
        if (midas == null || !midas.IsActive || midas.IsFree)
            return null;

        lock (user)
        {
            var now = DateTime.UtcNow;
            int listTid = extraData?.PackageListTableId ?? 0;
            var pending = user.CashShopReceipts.FirstOrDefault(entry =>
                entry.Value.ProductId == productId && entry.Value.ListTid == listTid);
            if (pending.Key != null)
            {
                // Confirmed newbie purchases are recovered through the receivable product list.
                if (pending.Value.JupiterConfirmed &&
                    (midas.ProductType is ProductType.LoginPackageShop or ProductType.OnepagePackageShop))
                    return null;
                return pending.Key;
            }

            var reward = new NetRewardData { PassPoint = new NetPassPointData() };
            bool granted = midas.ProductType switch
            {
                ProductType.CashShop => GrantCashShop(user, midas.ProductId, ref reward),
                ProductType.PackageShop => GrantPaidPackage(user, midas.ProductId, listTid, now, ref reward),
                ProductType.StepUpPackageShop => GrantStepUpPackage(user, midas.ProductId, false, now, ref reward),
                ProductType.CustomPackageShop => GrantCustomPackage(user, midas.ProductId, false, now, ref reward),
                ProductType.CampaignPackageShop => PurchaseCampaignPackage(user, midas.ProductId, now),
                ProductType.LoginPackageShop or ProductType.OnepagePackageShop =>
                    NewbiePackages.Purchase(user, midas, now, ref reward),
                ProductType.MonthlyAmount => GrantSubscription(user, midas.ProductId, now, ref reward),
                ProductType.CostumeShop => GrantCostumeShop(user, midas, ref reward),
                ProductType.PassCostumeShop => GrantPassCostumeShop(user, midas.ProductId, ref reward),
                ProductType.EventInAppShop => GrantEventShop(user, midas, now, ref reward),
                _ => false,
            };
            if (!granted)
                return null;

            string referenceId = $"dev-{Guid.NewGuid():N}";
            user.CashShopReceipts[referenceId] = new CashShopReceipt(productId, listTid, reward.ToByteArray());
            JsonDb.Save();
            return referenceId;
        }
    }

    public static ResGetJupiterOrderDetail GetSimulatedOrderDetail(User user, string referenceId)
    {
        var response = new ResGetJupiterOrderDetail { ReferenceId = referenceId };
        if (!GameConfig.Root.EnablePurchaseSimulation)
            return response;

        lock (user)
        {
            if (!user.CashShopReceipts.TryGetValue(referenceId, out var receipt))
                return response;

            response.Status = "PAY_SUCCESS";
            response.TransactionId = referenceId;
            response.OriginAmount = FindMidasProduct(receipt.ProductId)?.Cost?.Replace(',', '.') ?? "0";
            // Use the catalog amount as order metadata for the simulation.
            response.PayAmount = response.OriginAmount;
            response.PreferentialAmount = "0";
            response.CurrencyType = "USD";
            response.OrderInfo = "{}";
            if (!receipt.JupiterConfirmed)
            {
                user.CashShopReceipts[referenceId] = receipt with { JupiterConfirmed = true };
                JsonDb.Save();
            }
            return response;
        }
    }

    public static void AcknowledgeChargePurchase(User user, NetCentauriPurchaseExtraData? purchase)
    {
        if (purchase == null || !GameConfig.Root.EnablePurchaseSimulation ||
            !long.TryParse(purchase.ChargeAmount, out long amount) || amount <= 0)
            return;

        var midas = FindMidasProduct(purchase.ProductId);
        if (midas?.ProductType != ProductType.CashShop ||
            !GameData.Instance.CashShopRecords.TryGetValue(midas.ProductId, out var offer) ||
            offer.ProductType != CashShopProductType.Currency || offer.ProductId != (int)CurrencyType.ChargeCash ||
            offer.ProductValue != amount)
            return;

        lock (user)
        {
            var receipt = user.CashShopReceipts.FirstOrDefault(entry =>
                entry.Value.JupiterConfirmed && entry.Value.ProductId == purchase.ProductId &&
                (string.IsNullOrEmpty(purchase.BillId) || entry.Key == purchase.BillId));
            if (receipt.Key != null)
            {
                user.CashShopReceipts.Remove(receipt.Key);
                JsonDb.Save();
            }
        }
    }

    public static NetRewardData TakePendingReward(User user, string productId, string token)
    {
        lock (user)
        {
            string? receiptToken = string.IsNullOrEmpty(token)
                ? user.CashShopReceipts.FirstOrDefault(entry => entry.Value.ProductId == productId).Key
                : token;

            if (receiptToken == null || !user.CashShopReceipts.TryGetValue(receiptToken, out var receipt) || receipt.ProductId != productId)
                return EmptyReward();

            var reward = NetRewardData.Parser.ParseFrom(receipt.Reward);
            user.CashShopReceipts.Remove(receiptToken);
            JsonDb.Save();
            return reward;
        }
    }

    internal static void QueueRecoveredLoginReward(User user, int midasId, int offerId)
    {
        var product = GameData.Instance.mediasProductTable.Values.FirstOrDefault(x =>
            x.Id == midasId && x.ProductType == ProductType.LoginPackageShop && x.ProductId == offerId);
        if (product == null)
            return;

        var pending = user.CashShopReceipts.FirstOrDefault(entry =>
            entry.Value.ProductId == product.MidasProductIdProximabeta ||
            entry.Value.ProductId == product.MidasProductIdGamamobi);
        string? productId = pending.Key != null ? pending.Value.ProductId :
            !string.IsNullOrEmpty(product.MidasProductIdProximabeta) ? product.MidasProductIdProximabeta :
            product.MidasProductIdGamamobi;
        if (string.IsNullOrEmpty(productId) || NewbiePackages.RecoverFirstDay(user, offerId) is not { } reward)
            return;

        if (pending.Key != null)
        {
            var existingReward = NetRewardData.Parser.ParseFrom(pending.Value.Reward);
            existingReward.MergeFrom(reward);
            existingReward.IsEmptyReward = false;
            user.CashShopReceipts[pending.Key] = pending.Value with { Reward = existingReward.ToByteArray() };
        }
        else
        {
            string token = $"dev-{Guid.NewGuid():N}";
            user.CashShopReceipts[token] = new CashShopReceipt(productId, 0, reward.ToByteArray(), JupiterConfirmed: true);
        }
        JsonDb.Save();
    }

    public static NetInAppShopReceivableProductData[] GetPendingPurchases(User user)
    {
        lock (user)
            return user.CashShopReceipts.Select(entry => new NetInAppShopReceivableProductData
            {
                ProductId = entry.Value.ProductId,
                Token = entry.Key,
                SubTid = entry.Value.ListTid,
            }).ToArray();
    }

    private static NetRewardData EmptyReward() => new() { IsEmptyReward = true, PassPoint = new NetPassPointData() };

    private static MidasProductRecord? FindMidasProduct(string productId)
    {
        if (GameData.Instance.mediasProductTable.TryGetValue(productId, out var exact))
            return exact;

        return GameData.Instance.mediasProductTable.Values.FirstOrDefault(x =>
            string.Equals(x.MidasProductIdProximabeta, productId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(x.MidasProductIdGamamobi, productId, StringComparison.OrdinalIgnoreCase));
    }

    private static bool GrantCashShop(User user, int cashShopId, ref NetRewardData reward)
    {
        if (!GameData.Instance.CashShopRecords.TryGetValue(cashShopId, out var product) || !product.IsActive)
            return false;

        switch (product.ProductType)
        {
            case CashShopProductType.Currency:
                RewardUtils.AddSingleObject(user, ref reward, product.ProductId, RewardType.Currency, product.ProductValue);
                return true;
            case CashShopProductType.Item:
                RewardUtils.AddSingleObject(user, ref reward, product.ProductId, RewardType.Item, product.ProductValue);
                return true;
            case CashShopProductType.Package:
                return GrantPackageGroup(user, product.ProductId, ref reward);
            default:
                return false;
        }
    }

    public static NetRewardData ClaimFreePackage(User user, ReqGetFreePackage request)
    {
        var data = GameData.Instance;
        if (request.ProductType is (int)ProductType.StepUpPackageShop or (int)ProductType.CustomPackageShop)
        {
            lock (user)
            {
                var reward = EmptyReward();
                int id = request.PackageListTid > 0 ? request.PackageListTid : request.PackageShopTid;
                bool granted = request.ProductType == (int)ProductType.StepUpPackageShop
                    ? GrantStepUpPackage(user, id, true, DateTime.UtcNow, ref reward)
                    : GrantCustomPackage(user, id, true, DateTime.UtcNow, ref reward);
                if (granted)
                    JsonDb.Save();
                return reward;
            }
        }
        if (request.ProductType == (int)ProductType.EventInAppShop)
        {
            if (!data.EventInAppShopProductTable.TryGetValue(request.PackageShopTid, out var offer) ||
                !offer.IsFree)
                return EmptyReward();

            lock (user)
            {
                var reward = new NetRewardData { PassPoint = new NetPassPointData() };
                if (!GrantEventShopOffer(user, offer, DateTime.UtcNow, ref reward))
                    return EmptyReward();
                JsonDb.Save();
                return reward;
            }
        }

        if (request.ProductType != (int)ProductType.PackageShop ||
            !data.PackageListTable.TryGetValue(request.PackageListTid, out var list) ||
            (request.PackageShopTid != list.ProductId && request.PackageShopTid != list.PackageShopId) ||
            !data.PackageShopTable.TryGetValue(list.ProductId, out var package) || !package.IsFree)
            return EmptyReward();

        lock (user)
        {
            var reward = new NetRewardData { PassPoint = new NetPassPointData() };
            if (!GrantListedPackage(user, list, package, DateTime.UtcNow, ref reward))
                return EmptyReward();
            JsonDb.Save();
            return reward;
        }
    }

    private static bool GrantPaidPackage(User user, int packageShopId, int listTid, DateTime now, ref NetRewardData reward)
    {
        var data = GameData.Instance;
        if (!data.PackageShopTable.TryGetValue(packageShopId, out var package) || package.IsFree)
            return false;

        var list = listTid == 0
            ? data.PackageListTable.Values.FirstOrDefault(x => x.ProductId == packageShopId && x.IsActive)
            : data.PackageListTable.GetValueOrDefault(listTid);
        return list != null && list.ProductId == packageShopId &&
               GrantListedPackage(user, list, package, now, ref reward);
    }

    internal static bool IsShopOpen(InAppShopManagerRecord shop, DateTime now) =>
        (shop.StartDate == default || shop.StartDate <= now) && (shop.EndDate == default || now <= shop.EndDate);

    internal static bool IsPackageShopOpen(InAppShopCategory category, int shopId, DateTime now) =>
        GameData.Instance.InAppShopManagerTable.Values.Any(x =>
            x.ShopCategory == category && x.PackageShopId == shopId && IsShopOpen(x, now));

    internal static bool TryGetCustomChoices(CustomPackageShopRecord offer, IEnumerable<int> selection,
        out CustomPackageGroupRecord[] choices, bool requireComplete = true)
    {
        var table = GameData.Instance.CustomPackageGroupTable;
        var selectedIds = selection.Where(id => id != 0).ToArray();
        choices = selectedIds.Where(table.ContainsKey).Select(id => table[id]).ToArray();
        return (!requireComplete || choices.Length == offer.CustomGroupCount) && choices.Length == selectedIds.Length &&
               choices.All(x => x.CustomGroupId == offer.CustomGroupId && x.SlotNumber >= 1 &&
                                x.SlotNumber <= offer.CustomGroupCount) &&
               choices.Select(x => x.SlotNumber).Distinct().Count() == choices.Length;
    }

    private static bool GrantCustomPackage(User user, int id, bool free, DateTime now, ref NetRewardData reward)
    {
        var data = GameData.Instance;
        if (!data.CustomPackageShopTable.TryGetValue(id, out var offer) || offer.IsFree != free ||
            !IsPackageShopOpen(InAppShopCategory.CustomPackageShop, offer.CustomShopId, now) ||
            !user.CashShopCustomChoices.TryGetValue(id, out var selection) ||
            !TryGetCustomChoices(offer, selection, out var choices))
            return false;

        var period = GetPeriodStart(offer.BuyLimitType, now);
        int count = GetPurchaseCount(user.CashShopPackagePurchases.GetValueOrDefault(id), period);
        if ((offer.IsLimit && count >= offer.BuyLimitCount) || !GrantPackageGroup(user, offer.PackageGroupId, ref reward))
            return false;

        foreach (var choice in choices)
            RewardUtils.AddSingleObject(user, ref reward, choice.ProductId, choice.ProductType, choice.ProductValue);
        user.CashShopPackagePurchases[id] = new CashShopPackagePurchase(period, count + 1);
        return true;
    }

    internal static bool IsCampaignPackageOpen(int id, DateTime now) =>
        GameData.Instance.CampaignPackageShopTable.ContainsKey(id) &&
        GameData.Instance.InAppShopManagerTable.TryGetValue(id, out var manager) &&
        manager.ShopCategory == InAppShopCategory.CampaignPackageShop && IsShopOpen(manager, now);

    private static bool PurchaseCampaignPackage(User user, int id, DateTime now)
    {
        if (!IsCampaignPackageOpen(id, now) || user.CashShopPackagePurchases.ContainsKey(id))
            return false;
        user.CashShopPackagePurchases[id] = new CashShopPackagePurchase(now, 1);
        return true;
    }

    // Call with the user lock held. Both the purchase callback and recovery use the same claim IDs.
    internal static bool TryGrantCampaignPurchaseReward(User user, int id, ref NetRewardData reward)
    {
        var data = GameData.Instance;
        if (user.CashShopPackagePurchases.GetValueOrDefault(id) is not { Count: > 0 } ||
            !data.CampaignPackageShopTable.TryGetValue(id, out var package))
            return false;

        bool granted = false;
        foreach (var row in data.CampaignPackageGroupTable.Values.Where(x =>
                     x.PackageGroupId == package.PackageGroupId && x.RewardType == CampaignPackageRewardType.Purchase))
        {
            if (!user.CashShopCampaignClaims.Add(row.Id))
                continue;

            RewardUtils.AddSingleObject(user, ref reward, row.ProductId, row.ProductType, row.ProductValue);
            granted = true;
        }

        if (granted)
            reward.IsEmptyReward = false;
        return granted;
    }

    // Old simulated checkouts could record ownership without delivering the purchase reward.
    internal static void RecoverCampaignPurchaseRewards(User user)
    {
        if (!GameConfig.Root.EnablePurchaseSimulation)
            return;

        var data = GameData.Instance;
        bool recovered = false;
        foreach (int id in user.CashShopPackagePurchases.Keys)
        {
            if (!data.CampaignPackageShopTable.TryGetValue(id, out var package))
                continue;

            var midas = data.mediasProductTable.Values.FirstOrDefault(x =>
                x.Id == package.MidasProductId && x.ProductType == ProductType.CampaignPackageShop && x.ProductId == id);
            if (midas == null || user.CashShopReceipts.Values.Any(receipt =>
                    string.Equals(receipt.ProductId, midas.MidasProductIdProximabeta, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(receipt.ProductId, midas.MidasProductIdGamamobi, StringComparison.OrdinalIgnoreCase)))
                continue;

            var productId = midas.MidasProductIdProximabeta;
            if (string.IsNullOrEmpty(productId))
                productId = midas.MidasProductIdGamamobi;
            if (string.IsNullOrEmpty(productId))
                continue;

            var reward = EmptyReward();
            if (!TryGrantCampaignPurchaseReward(user, id, ref reward))
                continue;

            string referenceId = $"dev-{Guid.NewGuid():N}";
            user.CashShopReceipts[referenceId] = new CashShopReceipt(productId, 0, reward.ToByteArray(), JupiterConfirmed: true);
            recovered = true;
        }
        if (recovered)
            JsonDb.Save();
    }

    private static bool GrantStepUpPackage(User user, int id, bool free, DateTime now, ref NetRewardData reward)
    {
        var data = GameData.Instance;
        if (!data.StepUpPackageListTable.TryGetValue(id, out var step) || step.IsFree != free)
            return false;

        var shops = data.StepUpPackageShopTable.Values.Where(x => x.StepupGroupId == step.StepupGroupId)
            .Select(x => x.PackageShopId).ToHashSet();
        if (!data.InAppShopManagerTable.Values.Any(x =>
                x.ShopCategory == InAppShopCategory.StepUpPackageShop && shops.Contains(x.PackageShopId) &&
                IsShopOpen(x, now)))
            return false;

        var period = GetPeriodStart(step.BuyLimitType, now);
        int count = GetPurchaseCount(user.CashShopPackagePurchases.GetValueOrDefault(id), period);
        if (step.PreviousPackageId != 0 &&
            (!data.StepUpPackageListTable.TryGetValue(step.PreviousPackageId, out var previous) ||
             previous.StepupGroupId != step.StepupGroupId ||
             GetPurchaseCount(user.CashShopPackagePurchases.GetValueOrDefault(previous.Id),
                 GetPeriodStart(previous.BuyLimitType, now)) == 0))
            return false;

        if ((step.IsLimit && count >= step.BuyLimitCount) || !GrantPackageGroup(user, step.PackageGroupId, ref reward))
            return false;

        user.CashShopPackagePurchases[id] = new CashShopPackagePurchase(period, count + 1);
        return true;
    }

    private static bool GrantListedPackage(User user, PackageListRecord list, PackageShopRecord package,
        DateTime now, ref NetRewardData reward)
    {
        if (!list.IsActive)
            return false;
        var periodStart = GetPeriodStart(list.BuyLimitType, now);
        var previous = user.CashShopPackagePurchases.GetValueOrDefault(list.Id);
        int count = GetPurchaseCount(previous, periodStart);
        if ((list.IsLimit && count >= list.BuyLimitCount) || !GrantPackageGroup(user, package.PackageGroupId, ref reward))
            return false;
        user.CashShopPackagePurchases[list.Id] = new CashShopPackagePurchase(periodStart, count + 1);
        if (package.IsFree && list.Id == Phantom.Server.LobbyServer.Mission.ChallengeProgress.DailyPackageListId)
            user.AddTrigger(Trigger.BuyPackageListTid300109Check, 1);
        return true;
    }

    private static bool GrantEventShop(User user, MidasProductRecord midas, DateTime now, ref NetRewardData reward)
    {
        if (!GameData.Instance.EventInAppShopProductTable.TryGetValue(midas.ProductId, out var offer) ||
            offer.IsFree || offer.MidasProductId != midas.Id)
            return false;

        return GrantEventShopOffer(user, offer, now, ref reward);
    }

    private static bool GrantEventShopOffer(User user, EventInAppShopProductRecord offer, DateTime now, ref NetRewardData reward)
    {
        var periodStart = GetPeriodStart(offer.BuyLimitType, now);
        int count = GetPurchaseCount(user.EventShopPurchases.GetValueOrDefault(offer.Id), periodStart);
        if ((offer.BuyLimitType != ShopBuyLimitType.None && count >= offer.BuyLimitCount) ||
            !GrantPackageGroup(user, offer.PackageGroupId, ref reward))
            return false;

        user.EventShopPurchases[offer.Id] = new CashShopPackagePurchase(periodStart, count + 1);
        return true;
    }

    public static NetInAppShopBuyData[] GetPackageBuyData(User user, DateTime now)
    {
        lock (user)
        {
            var result = new List<NetInAppShopBuyData>();
            foreach (var (id, purchase) in user.CashShopPackagePurchases)
            {
                if (GameData.Instance.StepUpPackageListTable.TryGetValue(id, out var step))
                {
                    result.Add(new NetInAppShopBuyData
                    {
                        ProductType = (int)ProductType.StepUpPackageShop,
                        ShopTid = step.Id,
                        ListTid = step.Id,
                        BuyCount = GetPurchaseCount(purchase, GetPeriodStart(step.BuyLimitType, now)),
                    });
                    continue;
                }
                if (GameData.Instance.CustomPackageShopTable.TryGetValue(id, out var custom))
                {
                    result.Add(new NetInAppShopBuyData
                    {
                        ProductType = (int)ProductType.CustomPackageShop,
                        ShopTid = id,
                        ListTid = id,
                        BuyCount = GetPurchaseCount(purchase, GetPeriodStart(custom.BuyLimitType, now)),
                    });
                    continue;
                }
                if (GameData.Instance.CampaignPackageShopTable.ContainsKey(id))
                {
                    result.Add(new NetInAppShopBuyData
                    {
                        ProductType = (int)ProductType.CampaignPackageShop,
                        ShopTid = id,
                        BuyCount = purchase.Count,
                    });
                    continue;
                }
                if (GameData.Instance.PackageListTable.TryGetValue(id, out var list))
                {
                    // The client updates cached counters from the entries it receives.
                    result.Add(new NetInAppShopBuyData
                    {
                        ProductType = (int)ProductType.PackageShop,
                        ShopTid = list.ProductId,
                        ListTid = list.Id,
                        BuyCount = GetPurchaseCount(purchase, GetPeriodStart(list.BuyLimitType, now)),
                    });
                }
            }
            foreach (var (id, purchase) in user.EventShopPurchases)
            {
                if (GameData.Instance.EventInAppShopProductTable.TryGetValue(id, out var offer))
                {
                    result.Add(new NetInAppShopBuyData
                    {
                        ProductType = (int)ProductType.EventInAppShop,
                        ShopTid = offer.Id,
                        BuyCount = GetPurchaseCount(purchase, GetPeriodStart(offer.BuyLimitType, now)),
                    });
                }
            }
            foreach (int id in user.CashShopNewbiePurchases.Keys)
            {
                if (!GameData.Instance.NewbiePackageShopTable.TryGetValue(id, out var offer))
                    continue;

                var productType = offer.NewbiePackageType switch
                {
                    NewbiePackageType.LoginPackage => ProductType.LoginPackageShop,
                    NewbiePackageType.OnePagePackage => ProductType.OnepagePackageShop,
                    _ => ProductType.None,
                };
                if (productType != ProductType.None)
                {
                    result.Add(new NetInAppShopBuyData
                    {
                        ProductType = (int)productType,
                        ShopTid = offer.NewbiePackageId,
                        BuyCount = 1,
                    });
                }
            }
            return result.ToArray();
        }
    }

    private static int GetPurchaseCount(CashShopPackagePurchase? purchase, DateTime periodStart)
    {
        // Counts saved with the former Tuesday or first-day reset stay valid through their current cycle.
        return purchase != null && purchase.PeriodStart >= periodStart ? purchase.Count : 0;
    }

    private static DateTime GetPeriodStart(ShopBuyLimitType limit, DateTime now)
    {
        var resetDate = now.AddHours(-JsonDb.Instance.ResetHourUtcTime).Date;
        var nextCalendarDate = resetDate.AddDays(1);
        return limit switch
        {
            ShopBuyLimitType.Daily => resetDate,
            ShopBuyLimitType.Weekly => resetDate.AddDays(-(((int)resetDate.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7)),
            // At the evening UTC reset, the client's shop calendar has entered the next day.
            ShopBuyLimitType.Monthly => nextCalendarDate.AddDays(-nextCalendarDate.Day),
            _ => DateTime.MinValue,
        };
    }

    private static bool GrantSubscription(User user, int id, DateTime now, ref NetRewardData reward)
    {
        if (!GameData.Instance.MonthlyAmountTable.TryGetValue(id, out var offer) || offer.Period <= 0 ||
            !GrantPackageGroup(user, offer.BuyPackageGroupId, ref reward))
            return false;

        var current = user.CashShopSubscriptions.GetValueOrDefault(id);
        var start = current != null && current.ExpiresAt > now ? current.ExpiresAt : now;
        user.CashShopSubscriptions[id] = new CashShopSubscription(start.AddDays(offer.Period),
            current?.LastRewardDate ?? DateTime.MinValue);
        return true;
    }

    public static ResGetMonthlySubscriptionReward ClaimSubscriptionRewards(User user)
    {
        var response = new ResGetMonthlySubscriptionReward();
        var now = DateTime.UtcNow;
        var rewardDate = GetPeriodStart(ShopBuyLimitType.Daily, now);
        lock (user)
        {
            foreach (var (id, state) in user.CashShopSubscriptions.ToArray())
            {
                if (state.ExpiresAt <= now)
                    continue;
                response.DataList.Add(new NetMonthlySubscriptionData { Tid = id, ExpiredAt = state.ExpiresAt.Ticks });
                if (state.LastRewardDate >= rewardDate || !GameData.Instance.MonthlyAmountTable.TryGetValue(id, out var offer))
                    continue;
                var reward = new NetRewardData { PassPoint = new NetPassPointData() };
                if (!GrantPackageGroup(user, offer.DailyPackageGroupId, ref reward))
                    continue;
                user.CashShopSubscriptions[id] = state with { LastRewardDate = rewardDate };
                response.RewardList.Add(new NetMonthlySubscriptionReward { Tid = id, Reward = reward });
            }
            if (response.RewardList.Count > 0)
                JsonDb.Save();
        }
        return response;
    }

    private static bool GrantCostumeShop(User user, MidasProductRecord midas, ref NetRewardData reward)
    {
        if (!GameData.Instance.CostumeShopTable.TryGetValue(midas.ProductId, out var costume))
            return false;

        // The client offers Midnight Stealth from the costume preview using an active
        // Jupiter SKU, even though this specific CostumeShop row is marked inactive.
        const int midnightStealthOfferId = 3000801;
        const int midnightStealthMidasId = 83000801;
        const int midnightStealthCostumeId = 30017;
        bool isMidnightStealth = costume.Id == midnightStealthOfferId &&
                                 costume.CostumeId == midnightStealthCostumeId &&
                                 costume.MidasProductId == midnightStealthMidasId &&
                                 midas.Id == midnightStealthMidasId;
        if ((!costume.IsActive && !isMidnightStealth) ||
            (isMidnightStealth && user.CostumeList.Contains(costume.CostumeId)))
            return false;

        if (!GrantPackageGroup(user, costume.PackageGroupId, ref reward, allowEmpty: true))
            return false;
        if (!reward.CharacterCostume.Contains(costume.CostumeId))
            AddCostume(user, costume.CostumeId, ref reward);
        return true;
    }

    private static bool GrantPassCostumeShop(User user, int passCostumeShopId, ref NetRewardData reward)
    {
        if (!GameData.Instance.PassCostumeShopTable.TryGetValue(passCostumeShopId, out var costume))
            return false;

        AddCostume(user, costume.CostumeId, ref reward);
        return GrantPackageGroup(user, costume.PackageGroupId, ref reward, allowEmpty: true);
    }

    internal static bool GrantPackageGroup(User user, int packageGroupId, ref NetRewardData reward, bool allowEmpty = false)
    {
        var products = GameData.Instance.PackageGroupTable.Values
            .Where(x => x.PackageGroupId == packageGroupId)
            .ToList();
        if (products.Count == 0)
            return allowEmpty;

        foreach (var product in products)
            RewardUtils.AddSingleObject(user, ref reward, product.ProductId, product.ProductType, product.ProductValue);
        return true;
    }

    private static void AddCostume(User user, int costumeId, ref NetRewardData reward)
    {
        if (!user.CostumeList.Contains(costumeId))
            user.CostumeList.Add(costumeId);
        reward.CharacterCostume.Add(costumeId);
    }
}
