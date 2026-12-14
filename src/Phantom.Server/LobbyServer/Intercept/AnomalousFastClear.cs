using Phantom.Server.Models;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/Anomalous/FastClear")]
public class AnomalousFastClear : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFastClearInterceptAnomalous req = await ReadData<ReqFastClearInterceptAnomalous>();
        User user = GetUser();

        ResFastClearInterceptAnomalous response;
        lock (user)
            response = ClearBatch(user, req);
        await WriteDataAsync(response);
    }

    private static ResFastClearInterceptAnomalous ClearBatch(User user, ReqFastClearInterceptAnomalous req)
    {
        user.ResetDataIfNeeded();
        var daily = user.ResetableData;
        var state = daily.InterceptionAttempts;
        string batch = $"anomalous:{req.InterceptAnomalousId}:{req.Count}";
        var response = new ResFastClearInterceptAnomalous
        {
            TodayRemainingTickets = state.AnomalousTickets,
            MaxTicketCount = InterceptionAttemptState.MaxAnomalousTickets
        };
        if (state.QuickClears.TryGetValue(batch, out long damage))
        {
            response.DamageDealt = damage;
            response.RewardList.AddRange(InterceptionMissionProgress.ReadRewards(state, batch));
        }
        else if (req.Count > 0 && req.Count <= state.AnomalousTickets &&
            state.AnomalousDamage.TryGetValue(req.InterceptAnomalousId, out damage))
        {
            var batches = new Dictionary<string, long>(state.QuickClears) { [batch] = damage };
            state = state with { AnomalousTickets = state.AnomalousTickets - req.Count, QuickClears = batches };
            response.RewardList.AddRange(InterceptionMissionProgress.SaveAcceptedClear(
                user, state, daily.InterceptionTickets, req.Count, batch,
                inventory => InterceptionRewards.Anomalous(inventory, req.InterceptAnomalousId, damage)));
            response.DamageDealt = damage;
            response.TodayRemainingTickets = state.AnomalousTickets;
        }
        return response;
    }
}
