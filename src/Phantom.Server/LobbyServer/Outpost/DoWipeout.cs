using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/obtainfastbattlereward")]
public class DoWipeout : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainFastBattleReward req = await ReadData<ReqObtainFastBattleReward>();
        ResObtainFastBattleReward response = new();
        User user = GetUser();

        lock (user)
        {
            user.ResetDataIfNeeded();
            int used = user.ResetableData.WipeoutCount;
            if (GameData.Instance.OutpostFastBattles.TryGetValue(used, out var attempt) &&
                attempt.TimeMin > 0 && TryPay(user, attempt))
            {
                response.Reward = NetUtils.GetOutpostReward(user, TimeSpan.FromMinutes(attempt.TimeMin), true);
                user.ResetableData.WipeoutCount++;
                user.AddTrigger(Trigger.OutpostFastBattleReward, 1);
                JsonDb.Save();
            }

            response.FastBattleCount = user.ResetableData.WipeoutCount;
            foreach (var currency in user.Currency)
                response.Currencies.Add(new NetUserCurrencyData { Type = (int)currency.Key, Value = currency.Value });
        }

        await WriteDataAsync(response);
    }

    private static bool TryPay(User user, OutpostFastBattleRecord attempt)
    {
        if (attempt.PriceValue == 0)
            return true;
        if (attempt.PriceValue < 0)
            return false;
        if (attempt.PriceType != CurrencyType.FreeCash)
            return user.SubtractCurrency(attempt.PriceType, attempt.PriceValue);

        long free = Math.Clamp(user.GetCurrencyVal(CurrencyType.FreeCash), 0, attempt.PriceValue);
        long paid = attempt.PriceValue - free;
        if (!user.CanSubtractCurrency(CurrencyType.ChargeCash, paid))
            return false;

        if (free > 0)
            user.SubtractCurrency(CurrencyType.FreeCash, free);
        if (paid > 0)
            user.SubtractCurrency(CurrencyType.ChargeCash, paid);
        return true;
    }
}
