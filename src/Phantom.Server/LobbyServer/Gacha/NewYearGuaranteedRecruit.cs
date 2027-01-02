using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Gacha;

internal static class NewYearGuaranteedRecruit
{
    internal const int BannerId = 2002;
    internal const CurrencyType Ticket = CurrencyType.CharGuaranteed02Ticket;
    private const int RecruitEventId = 110003;
    private const int PullCount = 10;

    // January 1 at 00:00 through January 22 at 05:00 (exclusive), UTC+9.
    private static readonly DateTime Start = new(2026, 12, 31, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = new(2027, 1, 21, 20, 0, 0, DateTimeKind.Utc);

    internal static GachaTypeRecord? ActiveBanner(DateTime now)
    {
        var data = GameData.Instance;
        var banner = data.gachaTypes.GetValueOrDefault(BannerId);
        return now >= Start && now < End &&
               data.eventManagers.GetValueOrDefault(RecruitEventId)?.EventSystemType == EventSystemType.TicketGachaEvent &&
               banner is { Type: GachaPremiumType.GachaGuaranteed, EventId: RecruitEventId } &&
               GetTicketCost(banner) > 0 && FindChoice(0) != null
            ? banner : null;
    }

    internal static NetEventData? EventData(DateTime now) =>
        ActiveBanner(now) == null ? null : new()
        {
            Id = RecruitEventId,
            EventSystemType = (int)EventSystemType.TicketGachaEvent,
            EventStartDate = Start.Ticks,
            EventVisibleDate = Start.Ticks,
            EventEndDate = End.Ticks,
            EventDisableDate = End.Ticks
        };

    internal static bool IsComplete(User user) => user.GachaBannerMaxPulls.GetValueOrDefault(BannerId) > 0;

    internal static GachaSelectupListRecord_Raw? FindChoice(int id)
    {
        var data = GameData.Instance;
        if (id == 0)
            return data.GachaSelectupListTable.Values
                .Where(row => row.GachaTypeId == BannerId && data.CharacterTable.ContainsKey(row.CharacterId))
                .OrderByDescending(row => row.IsDefault).ThenBy(row => row.Order).ThenBy(row => row.Id)
                .FirstOrDefault();

        var choice = data.GachaSelectupListTable.GetValueOrDefault(id);
        return choice is { GachaTypeId: BannerId } && data.CharacterTable.ContainsKey(choice.CharacterId)
            ? choice : null;
    }

    internal static GachaSelectupListRecord_Raw? GetChoice(User user) =>
        FindChoice(user.GachaGuaranteedChoices.GetValueOrDefault(BannerId)) ?? FindChoice(0);

    internal static (long Cost, GachaSelectupListRecord_Raw Choice) ValidatePurchase(User user, GachaTypeRecord banner,
        ReqExecuteGacha request)
    {
        if (ActiveBanner(DateTime.UtcNow)?.Id != banner.Id || IsComplete(user))
            throw new BadHttpRequestException("This guaranteed recruitment is unavailable.");

        long cost = GetTicketCost(banner);
        if (request.Count != PullCount || request.IsDiscount || request.CurrencyType != (int)Ticket ||
            !user.CanSubtractCurrency(Ticket, cost))
            throw new BadHttpRequestException("Guaranteed recruitment requires the dedicated voucher for one ten-pull.");

        var choice = GetChoice(user) ?? throw new BadHttpRequestException("No guaranteed recruit is available.");
        return (cost, choice);
    }

    private static long GetTicketCost(GachaTypeRecord banner) =>
        banner.GachaPriceGroup.FirstOrDefault(price => price.GachaPriceType == (int)Ticket)?.GachaPriceValueCount10 ?? 0;
}

[GameRequest("/gacha/set/guaranteed", "/gacha/setguaranteed")]
public sealed class SetGachaGuaranteed : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetGachaGuaranteed>();
        var user = GetUser();

        lock (user)
        {
            if (NewYearGuaranteedRecruit.ActiveBanner(DateTime.UtcNow)?.Id != request.GachaTypeId ||
                NewYearGuaranteedRecruit.IsComplete(user) || request.GachaGuaranteedId == 0 ||
                NewYearGuaranteedRecruit.FindChoice(request.GachaGuaranteedId) == null)
                throw new BadHttpRequestException("Invalid guaranteed recruitment selection.");

            user.GachaGuaranteedChoices[request.GachaTypeId] = request.GachaGuaranteedId;
            JsonDb.Save();
        }

        await WriteDataAsync(new ResSetGachaGuaranteed());
    }
}
