using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Event;
using Phantom.Server.Utils;
using System.Text.Json;

namespace Phantom.Server.LobbyServer.Shop;

public static class NormalShopHelper
{
    public sealed record PurchaseRequest(int ProductId, int Order, int Quantity);
    public sealed record PurchasedProduct(ContentsShopProductRecord Product, int Order, int Quantity, int BuyCount);

    private const int MileageCategory = 8;
    private static bool IsRateUpRow(ContentsShopProductRecord p) =>
        p.GoodsType == RewardType.Character && p.PriceType == PriceType.Currency &&
        p.PriceId == (int)CurrencyType.GoldMileageTicket;
    private static bool IsCharacterRow(ContentsShopProductRecord p) => p.GoodsType == RewardType.Character;

    public static List<NetShopProductData> GetAllShopData(User user)
    {
        var result = new List<NetShopProductData>();

        foreach (var shop in GameData.Instance.ContentsShopTable.Values
                     .Where(s => s.ShopType == ShopType.MainShop)
                     // Several records describe later unlock stages of the same category.
                     // The client stores one ShopCategoryData per ShopCategoryType.
                     .GroupBy(s => s.ShopCategory)
                     .Select(g => SelectShopTier(user, g))
                     .OrderBy(s => s.Id))
        {
            NetShopProductData data;
            lock (user)
                data = BuildContentsShopData(user, shop);
            if (data.List.Count > 0)
                result.Add(data);
        }

        return result;
    }

    public static NetShopProductData GetShopData(User user, int shopCategory, bool reroll = false)
    {
        var shops = GameData.Instance.ContentsShopTable.Values.Where(s =>
            s.ShopType == ShopType.MainShop && (int)s.ShopCategory == shopCategory).ToArray();
        if (shops.Length == 0)
            return new NetShopProductData { ShopCategory = shopCategory };

        lock (user)
            return BuildContentsShopData(user, SelectShopTier(user, shops), reroll);
    }

    private static ContentsShopRecord SelectShopTier(User user, IEnumerable<ContentsShopRecord> shops)
    {
        var first = shops.MinBy(shop => shop.Id)!;
        if (!UsesCampaignShopTiers(first.ShopCategory))
            return first;

        return shops.Where(shop => shop.StageId <= 0 || user.IsStageCompleted(shop.StageId))
            .OrderByDescending(shop => shop.StageId).ThenBy(shop => shop.Id)
            .FirstOrDefault() ?? first;
    }

    private static bool UsesCampaignShopTiers(ShopCategoryType category) =>
        category is ShopCategoryType.ShopNormal or ShopCategoryType.ShopPvP;

    private static NetShopProductData BuildContentsShopData(User user, ContentsShopRecord shop, bool reroll = false)
    {
        var now = DateTime.UtcNow;
        var category = (int)shop.ShopCategory;
        bool isMileage = category == MileageCategory;
        bool isRecyclingShop = UsesRecyclingWeeklyReset(shop);
        if (isRecyclingShop)
            reroll = false;
        bool manualReroll = reroll;
        if (!user.NormalShopStates.TryGetValue(category, out var state))
        {
            state = new NormalShopState();
            user.NormalShopStates[category] = state;
            reroll = true;
        }
        state.PinnedBuyCounts ??= [];
        if (isMileage)
        {
            var products = state.ProductIdsByOrder
                .Where(x => GameData.Instance.ContentsShopProductTable.TryGetValue(x.Value, out var sp) && IsCharacterRow(sp))
                .Select(x => x.Key)
                .ToList();
            products.ForEach(p => state.ProductIdsByOrder.Remove(p));
        }

        bool usesDailyReset = UsesDailyReset(shop);
        bool needsSave = false;
        if ((usesDailyReset || isRecyclingShop) && state.RenewAt > 0 && state.NextRenewAt > 0)
        {
            // Re-anchor schedules saved with a midnight UTC boundary or an unaligned weekly boundary before checking expiry.
            var savedBoundary = new DateTime(state.RenewAt, DateTimeKind.Utc);
            long renewAt = GetRenewAt(shop, savedBoundary);
            long nextRenewAt = GetNextRenewAt(shop, savedBoundary);
            needsSave = state.RenewAt != renewAt || state.NextRenewAt != nextRenewAt;
            state.RenewAt = renewAt;
            state.NextRenewAt = nextRenewAt;
        }
        else if (shop.RenewType is not (RenewType.AutoDay or RenewType.AutoWeek or RenewType.AutoMonth) &&
                 state.NextRenewAt != 0)
        {
            state.NextRenewAt = 0;
            needsSave = true;
        }

        bool automaticRenewal = state.NextRenewAt > 0 && state.NextRenewAt <= now.Ticks;
        // Infrastructure Core stage 20 grants one extra free reset for the Common Shop.
        bool isCommonShop = shop.ShopCategory == ShopCategoryType.ShopNormal;
        bool tierChanged = UsesCampaignShopTiers(shop.ShopCategory) &&
            (state.ShopTid != 0 ? state.ShopTid != shop.Id :
                state.ProductIdsByOrder.Values.Any(id => GameData.Instance.ContentsShopProductTable.TryGetValue(id, out var row) &&
                    row.BundleId != shop.BundleId));
        state.ShopTid = shop.Id;
        int freeRenewLimit = isRecyclingShop ? 0 : isCommonShop && user.InfraCoreLvl >= 20 ? 2 : 1;
        if (automaticRenewal && (isCommonShop || usesDailyReset))
            state.RenewCount = 0;
        bool offersChanged = reroll || automaticRenewal || tierChanged || state.ProductIdsByOrder.Count == 0;
        if (offersChanged)
        {
            RollProducts(shop, state, reroll && state.ProductIdsByOrder.Count > 0);
            if (!tierChanged || reroll || automaticRenewal)
                state.BuyCountsByOrder.Clear();
            if (automaticRenewal) state.PinnedBuyCounts.Clear();
            state.RenewAt = GetRenewAt(shop, now);
            state.NextRenewAt = GetNextRenewAt(shop, now);
            state.DiscountPercentByOrder = null;
            if (manualReroll && (!automaticRenewal || isCommonShop || usesDailyReset))
                state.RenewCount++;
        }

        else if (isRecyclingShop)
        {
            needsSave |= ReconcileRecyclingStock(shop, state);
        }

        int? freeCreditOrder = GetFreeCreditOrder(category, state);
        if (isCommonShop && state.DiscountPercentByOrder == null)
        {
            state.DiscountPercentByOrder = [];
            foreach (var (order, productId) in state.ProductIdsByOrder)
            {
                if (order != freeCreditOrder &&
                    GameData.Instance.ContentsShopProductTable.TryGetValue(productId, out var product))
                    state.DiscountPercentByOrder.Add(order, RollDiscountPercent(product.DiscountProbId));
            }
            needsSave = true;
        }
        if (needsSave || (offersChanged && (state.NextRenewAt > 0 || shop.ShopCategory == ShopCategoryType.ShopPvP)))
            JsonDb.Save();

        var result = new NetShopProductData
        {
            ShopTid = shop.Id,
            ShopCategory = category,
            RenewCount = state.RenewCount,
            RenewAt = state.RenewAt,
            NextRenewAt = state.NextRenewAt,
            FreeRenewCount = Math.Max(0, freeRenewLimit - state.RenewCount),
        };

        foreach (var selection in state.ProductIdsByOrder.OrderBy(x => x.Key))
        {
            if (!GameData.Instance.ContentsShopProductTable.TryGetValue(selection.Value, out var product))
                continue;
            int discount = isCommonShop ? state.DiscountPercentByOrder?.GetValueOrDefault(selection.Key) ?? 0 : 0;
            result.List.Add(CreateProductInfo(product, state.BuyCountsByOrder.GetValueOrDefault(selection.Key),
                selection.Key == freeCreditOrder, discount));
        }
        if (isMileage)
        {
            foreach (var product in GetPinnedProducts(user, shop))
                result.List.Add(CreateProductInfo(product, state.PinnedBuyCounts.GetValueOrDefault(product.Id)));
        }

        return result;
    }

    private static int? GetFreeCreditOrder(int category, NormalShopState state)
    {
        if (category != (int)ShopCategoryType.ShopNormal)
            return null;

        return state.ProductIdsByOrder
            .Where(entry => GameData.Instance.ContentsShopProductTable.TryGetValue(entry.Value, out var product) &&
                IsCredit(product))
            .Select(entry => (int?)entry.Key).Min();
    }

    private static bool IsCredit(ContentsShopProductRecord product) =>
        product.GoodsType == RewardType.Currency && product.GoodsId == (int)CurrencyType.Gold;

    private static int RollDiscountPercent(int groupId)
    {
        if (groupId <= 0)
            return 0;

        var options = GameData.Instance.ShopDiscountProbTable.Values
            .Where(option => option.GroupId == groupId && option.ApplicationProb > 0).ToArray();
        long weight = options.Sum(option => (long)option.ApplicationProb);
        if (weight == 0)
            return 0;

        long roll = Random.Shared.NextInt64(weight);
        foreach (var option in options)
        {
            roll -= option.ApplicationProb;
            if (roll < 0)
                return Math.Clamp(option.DiscountRate > 100 ? option.DiscountRate / 100 : option.DiscountRate, 0, 100);
        }
        return 0;
    }

    private static int GetEffectivePrice(int basePrice, int discount, bool free) =>
        free ? 0 : (int)((long)basePrice * (100 - discount) / 100);

    private static NetShopProductInfoData CreateProductInfo(ContentsShopProductRecord product, int buyCount,
        bool free = false, int discount = 0)
    {
        // The client uses the response's goods and price fields to render product cards.
        return new NetShopProductInfoData
        {
            Order = product.ProductOrder,
            ProductId = product.Id,
            BuyLimitCount = free ? 1 : product.IsLimit ? product.BuyLimitCount : 0,
            BuyCount = buyCount,
            GoodsType = (int)product.GoodsType,
            GoodsId = product.GoodsId,
            GoodsValue = product.GoodsValue,
            PriceType = (int)product.PriceType,
            PriceId = product.PriceId,
            PriceValue = free ? 0 : product.PriceValue,
            DiscountedPrice = GetEffectivePrice(product.PriceValue, discount, free),
            Discount = discount,
            IsLimit = free || product.IsLimit,
            BundleId = product.BundleId,
            ProductProb = product.ProductProb,
            DiscountProbId = product.DiscountProbId,
            AddMark = (int)product.AddMark,
        };
    }

    private static long GetRenewAt(ContentsShopRecord shop, DateTime now)
    {
        if (shop.RenewType == RenewType.None) return 0;
        return GetRenewalBoundary(shop, now).Ticks;
    }

    private static long GetNextRenewAt(ContentsShopRecord shop, DateTime now)
    {
        // Renewal timestamps are part of the shop state. Returning `now +
        // period` makes every product-list response different and causes the
        // client to immediately request /shop/productlist again in a loop.
        // Use a stable UTC boundary instead.
        var days = shop.RenewType switch
        {
            RenewType.AutoDay => Math.Max(1, shop.RenewValue),
            RenewType.AutoWeek => Math.Max(1, shop.RenewValue) * 7,
            RenewType.AutoMonth => Math.Max(1, shop.RenewValue) * 30,
            _ => 0
        };

        return days == 0 ? 0 : GetRenewalBoundary(shop, now).AddDays(days).Ticks;
    }

    private static bool UsesDailyReset(ContentsShopRecord shop) =>
        shop.RenewType == RenewType.AutoDay;

    private static bool UsesRecyclingWeeklyReset(ContentsShopRecord shop) =>
        shop.ShopCategory == ShopCategoryType.ShopCooperationEvent && shop.RenewType == RenewType.AutoWeek;

    private static DateTime GetRenewalBoundary(ContentsShopRecord shop, DateTime now)
    {
        if (UsesRecyclingWeeklyReset(shop))
            // Tuesday at 05:00 in UTC+9 is Monday at the default Phantom reset hour.
            return User.GetWeeklyMissionResetTime(now);
        if (UsesDailyReset(shop))
            return User.GetDailyMissionDay(now).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
                .AddHours(JsonDb.Instance.ResetHourUtcTime);
        return now.Date;
    }

    public static bool TryGetSelectedProduct(User user, int shopCategory, int order, int productId,
        out ContentsShopProductRecord? product, out NormalShopState? state)
    {
        product = null;
        state = null;
        _ = GetShopData(user, shopCategory);

        if (!user.NormalShopStates.TryGetValue(shopCategory, out state))
            return false;

        // Some client versions send the list index instead of ProductOrder.
        // ProductId is authoritative because it is the value returned in the
        // current user's shop list.
        if (!state.ProductIdsByOrder.TryGetValue(order, out int selectedId) || selectedId != productId)
        {
            var selected = state.ProductIdsByOrder.FirstOrDefault(x => x.Value == productId);
            if (selected.Value != productId)
                return false;
        }

        // Characters are only valid through the pinned list
        if (shopCategory == MileageCategory &&
            GameData.Instance.ContentsShopProductTable.TryGetValue(productId, out var characterCheck) &&
            IsCharacterRow(characterCheck))
            return false;

        return GameData.Instance.ContentsShopProductTable.TryGetValue(productId, out product);
    }

    public static void AddBuyCount(NormalShopState state, int order, int quantity)
    {
        state.BuyCountsByOrder[order] = state.BuyCountsByOrder.GetValueOrDefault(order) + quantity;
    }

    public static bool TryPurchase(User user, int shopCategory, IReadOnlyCollection<PurchaseRequest> requests,
        out List<PurchasedProduct> purchased, out List<NetUserCurrencyData> currencies, out List<NetUserItemData> items)
    {
        lock (user)
            return TryPurchaseLocked(user, shopCategory, requests, out purchased, out currencies, out items);
    }

    private static bool TryPurchaseLocked(User user, int shopCategory, IReadOnlyCollection<PurchaseRequest> requests,
        out List<PurchasedProduct> purchased, out List<NetUserCurrencyData> currencies, out List<NetUserItemData> items)
    {
        purchased = [];
        currencies = [];
        items = [];
        if (requests.Count == 0 || requests.Any(x => x.Quantity <= 0))
            return false;

        var resolved = new List<(PurchaseRequest Request, ContentsShopProductRecord Product, NormalShopState State, bool Pinned, int Price)>();
        foreach (var request in requests)
        {
            // Active banner rate-up units (Mileage shop only)
            if (TryGetPinnedProduct(user, shopCategory, request.ProductId, out var pinnedProduct) && pinnedProduct != null)
            {
                _ = GetShopData(user, shopCategory); // makes sure state exists and the daily reset ran
                var pinnedState = user.NormalShopStates[shopCategory];
                pinnedState.PinnedBuyCounts ??= [];
                int pinnedCount = pinnedState.PinnedBuyCounts.GetValueOrDefault(pinnedProduct.Id);
                long pending = resolved.Where(entry => entry.Pinned && entry.Product.Id == pinnedProduct.Id)
                    .Sum(entry => (long)entry.Request.Quantity);
                if (pinnedProduct.IsLimit && pinnedCount + pending + request.Quantity > pinnedProduct.BuyLimitCount)
                    return false;

                resolved.Add((request with { Order = pinnedProduct.ProductOrder }, pinnedProduct, pinnedState, true,
                    pinnedProduct.PriceValue));
                continue;
            }

            if (!TryGetSelectedProduct(user, shopCategory, request.Order, request.ProductId, out var product, out var state) ||
                product == null || state == null)
                return false;

            int actualOrder = state.ProductIdsByOrder.First(x => x.Value == product.Id).Key;
            var normalizedRequest = request with { Order = actualOrder };
            int currentBuyCount = state.BuyCountsByOrder.GetValueOrDefault(actualOrder);
            bool free = actualOrder == GetFreeCreditOrder(shopCategory, state);
            long pendingAtOrder = resolved.Where(entry => !entry.Pinned && entry.Request.Order == actualOrder)
                .Sum(entry => (long)entry.Request.Quantity);
            if ((free || product.IsLimit) && currentBuyCount + pendingAtOrder + request.Quantity > (free ? 1 : product.BuyLimitCount))
                return false;

            int discount = shopCategory == (int)ShopCategoryType.ShopNormal
                ? state.DiscountPercentByOrder?.GetValueOrDefault(actualOrder) ?? 0 : 0;
            resolved.Add((normalizedRequest, product, state, false, GetEffectivePrice(product.PriceValue, discount, free)));
        }

        if (resolved.Any(entry => (long)entry.Product.GoodsValue * entry.Request.Quantity > int.MaxValue ||
            (entry.Product.GoodsType == RewardType.Character &&
             !GameData.Instance.CharacterTable.ContainsKey(entry.Product.GoodsId))))
            return false;

        var currencyCosts = resolved
            .Where(x => x.Price > 0 && x.Product.PriceType == PriceType.Currency)
            .GroupBy(x => (CurrencyType)x.Product.PriceId)
            .ToDictionary(x => x.Key, x => x.Sum(y => (long)y.Price * y.Request.Quantity));
        var itemCosts = resolved
            .Where(x => x.Price > 0 && x.Product.PriceType == PriceType.Item)
            .GroupBy(x => x.Product.PriceId)
            .ToDictionary(x => x.Key, x => x.Sum(y => checked(y.Price * y.Request.Quantity)));

        if (currencyCosts.TryGetValue(CurrencyType.FreeCash, out long gemCost))
        {
            long freeGemCost = Math.Min(gemCost, user.Currency.GetValueOrDefault(CurrencyType.FreeCash));
            long paidGemCost = gemCost - freeGemCost;
            currencyCosts[CurrencyType.FreeCash] = freeGemCost;
            if (paidGemCost > 0)
                currencyCosts[CurrencyType.ChargeCash] =
                    checked(currencyCosts.GetValueOrDefault(CurrencyType.ChargeCash) + paidGemCost);
        }

        if (currencyCosts.Any(x => !user.CanSubtractCurrency(x.Key, x.Value)) ||
            itemCosts.Any(x => (user.Items.FirstOrDefault(i => i.ItemType == x.Key)?.Count ?? 0) < x.Value))
            return false;

        foreach (var cost in currencyCosts)
        {
            if (cost.Value > 0)
                user.SubtractCurrency(cost.Key, cost.Value);
            currencies.Add(new NetUserCurrencyData
            {
                Type = (int)cost.Key,
                Value = user.GetCurrencyVal(cost.Key),
            });
        }

        foreach (var cost in itemCosts)
        {
            var item = user.Items.First(i => i.ItemType == cost.Key);
            user.RemoveItemBySerialNumber(item.Isn, cost.Value);
            items.Add(new NetUserItemData { Tid = item.ItemType, Isn = item.Isn, Count = item.Count });
        }

        foreach (var entry in resolved)
        {
            int newCount;
            if (entry.Pinned)
            {
                newCount = entry.State.PinnedBuyCounts.GetValueOrDefault(entry.Product.Id) + entry.Request.Quantity;
                entry.State.PinnedBuyCounts[entry.Product.Id] = newCount;
            }
            else
            {
                AddBuyCount(entry.State, entry.Request.Order, entry.Request.Quantity);
                newCount = entry.State.BuyCountsByOrder[entry.Request.Order];
            }

            purchased.Add(new PurchasedProduct(entry.Product, entry.Request.Order, entry.Request.Quantity, newCount));
        }

        return true;
    }

    private static bool ReconcileRecyclingStock(ContentsShopRecord shop, NormalShopState state)
    {
        // These product IDs identify the weekly storefront. The bundle also contains alternate offers.
        var weekly = GameData.Instance.ContentsShopProductTable.Values
            .Where(p => p.BundleId == shop.BundleId && p.Id is >= 14000001 and <= 14000017)
            .ToDictionary(p => p.ProductOrder, p => p.Id);

        var previous = state.ProductIdsByOrder;
        if (previous.Count == weekly.Count && weekly.All(p => previous.GetValueOrDefault(p.Key) == p.Value))
            return false;

        foreach (int order in state.BuyCountsByOrder.Keys.ToArray())
            if (!weekly.TryGetValue(order, out int id) || previous.GetValueOrDefault(order) != id)
                state.BuyCountsByOrder.Remove(order);

        state.ProductIdsByOrder = weekly;
        return true;
    }

    private static void RollProducts(ContentsShopRecord shop, NormalShopState state, bool avoidPrevious)
    {
        if (UsesRecyclingWeeklyReset(shop))
        {
            ReconcileRecyclingStock(shop, state);
            return;
        }

        var previous = state.ProductIdsByOrder;
        var next = new Dictionary<int, int>();

        var rows = GameData.Instance.ContentsShopProductTable.Values
            .Where(p => p.BundleId == shop.BundleId);
        if ((int)shop.ShopCategory == MileageCategory)
            rows = rows.Where(p => !IsCharacterRow(p)); // characters come only from the pinned rate-up list

        foreach (var group in rows.GroupBy(p => p.ProductOrder).OrderBy(group => group.Key))
        {
            var candidates = group.ToList();
            if (shop.ShopCategory == ShopCategoryType.ShopNormal && next.Count == 0)
            {
                var credit = candidates.Where(IsCredit).OrderBy(product => product.PriceValue).FirstOrDefault();
                if (credit != null)
                {
                    next[group.Key] = credit.Id;
                    continue;
                }
            }
            if (avoidPrevious && candidates.Count > 1 && previous.TryGetValue(group.Key, out int previousId))
                candidates.RemoveAll(x => x.Id == previousId);

            int totalWeight = candidates.Sum(x => Math.Max(0, x.ProductProb));
            ContentsShopProductRecord selected;
            if (totalWeight == 0)
            {
                selected = candidates[Random.Shared.Next(candidates.Count)];
            }
            else
            {
                int roll = Random.Shared.Next(totalWeight);
                selected = candidates[0];
                foreach (var candidate in candidates)
                {
                    roll -= Math.Max(0, candidate.ProductProb);
                    if (roll < 0) { selected = candidate; break; }
                }
            }

            next[group.Key] = selected.Id;
        }

        state.ProductIdsByOrder = next;
    }
    private static List<ContentsShopProductRecord> GetPinnedProducts(User user, ContentsShopRecord shop)
    {
        if ((int)shop.ShopCategory != MileageCategory) return [];

        var ordered = GachaUtils.GetActiveRateUpIdsOrdered(user);
        if (ordered.Count == 0) return [];

        var rank = new Dictionary<int, int>();
        for (int i = 0; i < ordered.Count; i++) rank[ordered[i]] = i;

        return GameData.Instance.ContentsShopProductTable.Values
            .Where(p => p.BundleId == shop.BundleId && IsRateUpRow(p) && rank.ContainsKey(p.GoodsId))
            .GroupBy(p => p.GoodsId)
            .Select(g => g.OrderBy(p => p.ProductOrder).ThenBy(p => p.Id).First())
            .OrderBy(p => rank[p.GoodsId])
            .ToList();
    }

    private static bool TryGetPinnedProduct(User user, int shopCategory, int productId,
        out ContentsShopProductRecord? product)
    {
        product = null;
        if (shopCategory != MileageCategory) return false;

        var shop = GameData.Instance.ContentsShopTable.Values.FirstOrDefault(s =>
            s.ShopType == ShopType.MainShop && (int)s.ShopCategory == shopCategory);
        if (shop == null) return false;

        product = GetPinnedProducts(user, shop).FirstOrDefault(p => p.Id == productId);
        return product != null;
    }
}
