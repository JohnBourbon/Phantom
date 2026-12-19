using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost.Dispatch;

[GameRequest("/Outpost/ResetDispatchList")]
public class ResetDispatchList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqResetDispatchList>();
        User user = GetUser();
        ResResetDispatchList response = new();

        lock (user)
        {
            var data = GameData.Instance;
            int nextReset = user.UserDispatchData.Today == user.GetDateDay() ? user.DispatchResetCount + 1 : 1;
            var reset = data.DispatchResetTable.Values.FirstOrDefault(row => row.Id == nextReset);
            var currency = reset?.CurrencyType ?? CurrencyType.FreeCash;
            int cost = reset?.CurrencyValue ?? 50;
            if (TryPay(user, currency, cost))
            {
                GetDispatchList.RefreshBoard(user, rerollOpenSlots: true);
                user.DispatchResetCount++;
                JsonDb.Save();
            }

            foreach (var type in new[] { currency, CurrencyType.FreeCash, CurrencyType.ChargeCash }.Distinct())
                response.Currencies.Add(new NetUserCurrencyData
                {
                    Type = (int)type,
                    Value = user.Currency.GetValueOrDefault(type)
                });

            response.DispatchList.AddRange((user.UserDispatchData.dispatchDatas ?? [])
                .Where(entry => data.DispatchTable.ContainsKey(entry.Tid))
                .OrderByDescending(entry => entry.IsRun)
                .DistinctBy(entry => entry.Tid));
            response.DispatchResetCount = user.DispatchResetCount;
        }

        await WriteDataAsync(response);
    }

    private static bool TryPay(User user, CurrencyType currency, int cost)
    {
        if (cost <= 0)
            return cost == 0;
        if (currency != CurrencyType.FreeCash)
            return user.SubtractCurrency(currency, cost);

        long free = Math.Clamp(user.Currency.GetValueOrDefault(CurrencyType.FreeCash), 0, cost);
        long paid = cost - free;
        if (!user.CanSubtractCurrency(CurrencyType.ChargeCash, paid))
            return false;

        if (free > 0)
            user.SubtractCurrency(CurrencyType.FreeCash, free);
        if (paid > 0)
            user.SubtractCurrency(CurrencyType.ChargeCash, paid);
        return true;
    }
}
