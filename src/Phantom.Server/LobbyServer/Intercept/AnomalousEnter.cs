using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/Anomalous/Enter")]
public class EnterAnomalousIntercept : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterInterceptAnomalous req = await ReadData<ReqEnterInterceptAnomalous>();
        User user = GetUser();
        lock (user)
        {
            user.ResetDataIfNeeded();
            var daily = user.ResetableData;
            var state = daily.InterceptionAttempts;
            long enteredAt = req.AntiCheatBattleTLogAdditionalInfo?.ClientLocalTime ?? 0;
            if (daily.InterceptionTickets > 0 &&
                GameData.Instance.InterceptAnomalous.ContainsKey(req.InterceptAnomalousId) &&
                (enteredAt == 0 || enteredAt > state.LastFinishedAnomalousEnteredAt) &&
                (enteredAt == 0 || enteredAt >= state.PendingAnomalousEnteredAt))
            {
                JsonDb.SaveInterception(user, state with
                {
                    PendingAnomalousBoss = req.InterceptAnomalousId,
                    PendingAnomalousEnteredAt = enteredAt
                }, daily.InterceptionTickets);
            }
        }

        ResEnterInterceptAnomalous response = new();

        await WriteDataAsync(response);
    }
}
