using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/user/wallpaper/buy")]
public class BuyWallpaper : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqBuyLobbyDecoBackground req = await ReadData<ReqBuyLobbyDecoBackground>();
        ResBuyLobbyDecoBackground response = new();
        User user = GetUser();

        lock (user)
        {
            if (!user.LobbyDecoBackgroundList.Contains(req.LobbyDecoBackgroundId))
            {
                if (!GameData.Instance.LobbyDecoBackgroundTable.TryGetValue(req.LobbyDecoBackgroundId, out var background))
                    throw new BadHttpRequestException("Lobby background not found");

                if (background.ConditionCampaignStageClear > 0 && !user.IsStageCompleted(background.ConditionCampaignStageClear))
                    throw new BadHttpRequestException("Lobby background campaign requirement not met");

                if (background.PriceType != PriceType.Currency || background.PriceCount <= 0 ||
                    !Enum.IsDefined((CurrencyType)background.PriceId) || background.PriceId == (int)CurrencyType.None)
                    throw new BadHttpRequestException("Invalid lobby background price");

                ChargePrice(user, (CurrencyType)background.PriceId, background.PriceCount, response);
                user.LobbyDecoBackgroundList.Add(background.Id);
                JsonDb.Save();
            }

            response.OwnedLobbyDecoBackgroundIdList.AddRange(user.LobbyDecoBackgroundList);
        }

        await WriteDataAsync(response);
    }

    private static void ChargePrice(User user, CurrencyType currency, int price, ResBuyLobbyDecoBackground response)
    {
        long available = user.Currency.GetValueOrDefault(currency);
        if (currency == CurrencyType.FreeCash && available < price)
        {
            long paidPrice = price - available;
            if (!user.SubtractCurrency(CurrencyType.ChargeCash, paidPrice))
                throw new BadHttpRequestException("Insufficient diamonds");

            user.Currency[CurrencyType.FreeCash] = 0;
            AddBalance(CurrencyType.ChargeCash);
        }
        else if (!user.SubtractCurrency(currency, price))
        {
            throw new BadHttpRequestException("Insufficient currency");
        }

        AddBalance(currency);

        void AddBalance(CurrencyType type)
        {
            response.Currencies.Add(new NetUserCurrencyData
            {
                Type = (int)type,
                Value = user.Currency.GetValueOrDefault(type)
            });
        }
    }
}
