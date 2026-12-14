using Phantom.Server.Models;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/Anomalous/Data")]
public class GetAnomalousData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqInterceptAnomalousData req = await ReadData<ReqInterceptAnomalousData>();

        User user = GetUser();
        ResInterceptAnomalousData response;
        lock (user)
        {
            user.ResetDataIfNeeded();
            var state = user.ResetableData.InterceptionAttempts;
            response = new()
            {
                InterceptAnomalousManagerId = 101,
                TodayRemainingTickets = state.AnomalousTickets,
                MaxTicketCount = InterceptionAttemptState.MaxAnomalousTickets
            };
            foreach (var (id, damage) in state.AnomalousDamage)
                response.ThisWeekClearData.Add(new ResInterceptAnomalousData.Types.ClearData
                {
                    InterceptAnomalousId = id,
                    MaxDamageDealt = damage
                });
        }
        await WriteDataAsync(response);
    }
}
