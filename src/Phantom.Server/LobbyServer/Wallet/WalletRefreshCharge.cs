using Phantom.Server.Data;
using Phantom.Server.LobbyServer.Shop.InApp;

namespace Phantom.Server.LobbyServer.Wallet;

[GameRequest("/wallet/refreshcharge")]
public class WalletRefreshCharge : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqRefreshChargeCurrencyData req = await ReadData<ReqRefreshChargeCurrencyData>();
        User user = GetUser();
        InAppPurchaseHelper.AcknowledgeChargePurchase(user, req.TxCentauriExtra);

        ResRefreshChargeCurrencyData response = new()
        {
            FreeCash = new() { Type = (int)CurrencyType.FreeCash },
            ChargeCash = new() { Type = (int)CurrencyType.ChargeCash }
        };

        foreach (KeyValuePair<CurrencyType, long> item in user.Currency)
        {
            if (item.Key == CurrencyType.FreeCash)
            {
                response.FreeCash.Type = (int)item.Key;
                response.FreeCash.Value = item.Value;
            }
            else if (item.Key == CurrencyType.ChargeCash)
            {
                response.ChargeCash.Type = (int)item.Key;
                response.ChargeCash.Value = item.Value;
            }
        }
        await WriteDataAsync(response);
    }
}
