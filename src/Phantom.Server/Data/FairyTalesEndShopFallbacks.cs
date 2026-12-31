using Phantom.Server.Utils;

namespace Phantom.Server.Data;

internal static class FairyTalesEndShopFallbacks
{
    internal const int EventId = 40129;
    internal const int ShopId = 9012901;
    private const int TemplateShopId = 9012601;
    private const int DorothyGoddessId = 447401;
    private const int DorothyMileageProductId = 17100167;
    private const int SnowWhiteMileageProductId = 17100118;

    internal static void Apply(GameData data)
    {
        AddEventCatalog(data);
        AddDorothyMileageOffer(data);
    }

    private static void AddEventCatalog(GameData data)
    {
        if (!data.ContentsShopTable.TryGetValue(ShopId, out var shop) ||
            data.ContentsShopProductTable.Values.Any(product => product.BundleId == shop.BundleId) ||
            !data.ContentsShopTable.TryGetValue(TemplateShopId, out var templateShop))
            return;

        var story = data.EventStoryTable.Values.FirstOrDefault(row => row.EventId == EventId && row.ContentsShopId == ShopId);
        var templateStory = data.EventStoryTable.Values.FirstOrDefault(row => row.ContentsShopId == TemplateShopId);
        if (story is not { EventItemId: > 0 } || templateStory is not { EventItemId: > 0 } ||
            !data.AutoChargeTable.TryGetValue(story.AutoChargeId, out var tickets) || tickets.ItemId <= 0 ||
            !data.AutoChargeTable.TryGetValue(templateStory.AutoChargeId, out var templateTickets) || templateTickets.ItemId <= 0)
            return;

        // This revision has the shop header but no products. Keep common supplies and
        // ticket refills from a populated event shop, without carrying over its title.
        var products = data.ContentsShopProductTable.Values
            .Where(product => product.BundleId == templateShop.BundleId &&
                product.GoodsType is RewardType.Item or RewardType.Currency)
            .Where(product =>
                (product.PriceType == PriceType.Item && product.PriceId == templateStory.EventItemId) ||
                (product.GoodsType == RewardType.Item && product.GoodsId == templateTickets.ItemId &&
                    product.PriceType == PriceType.Currency))
            .Select(product => new ContentsShopProductRecord
            {
                Id = shop.BundleId * 100 + product.Id % 100,
                BundleId = shop.BundleId,
                ProductOrder = product.ProductOrder,
                ProductProb = product.ProductProb,
                IsLimit = product.IsLimit,
                BuyLimitCount = product.BuyLimitCount,
                GoodsType = product.GoodsType,
                GoodsId = product.GoodsType == RewardType.Item && product.GoodsId == templateTickets.ItemId
                    ? tickets.ItemId : product.GoodsId,
                GoodsValue = product.GoodsValue,
                PriceType = product.PriceType,
                PriceId = product.PriceType == PriceType.Item ? story.EventItemId : product.PriceId,
                PriceValue = product.PriceValue,
                DiscountProbId = product.DiscountProbId,
                AddMark = product.AddMark,
            }).ToArray();

        if (products.Length == 0 || products.Any(product => data.ContentsShopProductTable.ContainsKey(product.Id)))
            return;

        foreach (var product in products)
            data.ContentsShopProductTable.Add(product.Id, product);
        Logging.WriteLine($"Fairy Tale's End shop: loaded {products.Length} fallback products for shop {ShopId}.");
    }

    private static void AddDorothyMileageOffer(GameData data)
    {
        if (!data.CharacterTable.ContainsKey(DorothyGoddessId) ||
            !data.ContentsShopProductTable.TryGetValue(SnowWhiteMileageProductId, out var template) ||
            template.PriceType != PriceType.Currency || template.PriceId != (int)CurrencyType.GoldMileageTicket ||
            data.ContentsShopProductTable.Values.Any(product => product.GoodsType == RewardType.Character &&
                product.GoodsId == DorothyGoddessId && product.PriceType == PriceType.Currency &&
                product.PriceId == (int)CurrencyType.GoldMileageTicket))
            return;

        // NormalShopHelper only offers this product while Dorothy's pickup is active.
        if (data.ContentsShopProductTable.TryAdd(DorothyMileageProductId, new ContentsShopProductRecord
        {
            Id = DorothyMileageProductId,
            BundleId = template.BundleId,
            ProductOrder = template.ProductOrder - 1,
            IsLimit = template.IsLimit,
            BuyLimitCount = template.BuyLimitCount,
            GoodsType = RewardType.Character,
            GoodsId = DorothyGoddessId,
            GoodsValue = 1,
            PriceType = PriceType.Currency,
            PriceId = (int)CurrencyType.GoldMileageTicket,
            PriceValue = 200,
        }))
            Logging.WriteLine("Mileage Shop: loaded the fallback Gold Mileage offer for Dorothy: Goddess.");
    }
}
