using Phantom.Server.Data;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Gacha;

internal static class StepUpRecruitment
{
    internal static bool IsComplete(User user, GachaTypeRecord banner) =>
        RequiredPulls(banner) is > 0 and var count &&
        user.GachaBannerMaxPulls.GetValueOrDefault(banner.Id) >= count;

    internal static (long Free, long Paid) ValidatePurchase(User user, GachaTypeRecord banner, ReqExecuteGacha request)
    {
        var currency = (CurrencyType)request.CurrencyType;
        int count = RequiredPulls(banner);
        if (count == 0 || request.Count != count || IsComplete(user, banner) || !PreviousStepsComplete(user, banner) ||
            currency is not (CurrencyType.FreeCash or CurrencyType.ChargeCash))
            throw new BadHttpRequestException("This Step Up Recruit stage is unavailable.");

        var data = GameData.Instance;
        if (banner.GachaPlayMaxCountRewardId > 0 && data.GetRewardTableEntry(banner.GachaPlayMaxCountRewardId) == null)
            throw new BadHttpRequestException("This Step Up Recruit reward is unavailable.");

        var price = banner.GachaPriceGroup.FirstOrDefault(row => row.GachaPriceType == (int)CurrencyType.FreeCash ||
            row.GachaPriceType == (int)CurrencyType.ChargeCash);
        int cost = count == 1 ? price?.GachaPriceValueCount1 ?? 0 : price?.GachaPriceValueCount10 ?? 0;
        if (cost <= 0)
            throw new BadHttpRequestException("This Step Up Recruit price is unavailable.");

        long free = currency == CurrencyType.FreeCash ? Math.Min(cost, user.Currency.GetValueOrDefault(CurrencyType.FreeCash)) : 0;
        long paid = cost - free;
        if (paid > user.Currency.GetValueOrDefault(CurrencyType.ChargeCash))
            throw new BadHttpRequestException("Insufficient gems for Step Up Recruit.");

        return (free, paid);
    }

    internal static NetRewardData? GrantCompletionReward(User user, GachaTypeRecord banner)
    {
        if (banner.GachaPlayMaxCountRewardId <= 0 || user.StepUpCompletionRewards.Contains(banner.Id) ||
            !IsComplete(user, banner) || !PreviousStepsComplete(user, banner) ||
            GameData.Instance.GetRewardTableEntry(banner.GachaPlayMaxCountRewardId) is not { } reward)
            return null;

        var result = RewardUtils.RegisterRewardsForUser(user, reward);
        user.StepUpCompletionRewards.Add(banner.Id);
        return result;
    }

    internal static bool RestoreMissingRewards(User user)
    {
        bool granted = false;
        foreach (var banner in GameData.Instance.gachaTypes.Values)
            if (banner.Type == GachaPremiumType.GachaStepup && GrantCompletionReward(user, banner) != null)
                granted = true;
        return granted;
    }

    private static int RequiredPulls(GachaTypeRecord banner) => banner.GachaProvideCountType switch
    {
        GachaProvideCountType.OneOnly => 1,
        GachaProvideCountType.TenOnly => 10,
        _ => 0
    };

    private static bool PreviousStepsComplete(User user, GachaTypeRecord banner)
    {
        var seen = new HashSet<int> { banner.Id };
        int eventId = banner.EventId;
        var data = GameData.Instance;
        while (banner.PreviousGachaId != 0)
        {
            if (!seen.Add(banner.PreviousGachaId) || !data.gachaTypes.TryGetValue(banner.PreviousGachaId, out var previous) ||
                previous.Type != GachaPremiumType.GachaStepup || previous.EventId != eventId || !IsComplete(user, previous))
                return false;
            banner = previous;
        }
        return true;
    }
}
