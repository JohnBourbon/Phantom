using Phantom.Server.Database;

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
            TodayRemainingTickets = daily.InterceptionTickets,
            MaxTicketCount = JsonDb.Instance.MaxInterceptionCount
        };
        if (state.QuickClears.TryGetValue(batch, out long damage))
        {
            response.DamageDealt = damage;
            response.RewardList.AddRange(InterceptionMissionProgress.ReadRewards(state, batch));
        }
        else if (req.Count > 0 && req.Count <= daily.InterceptionTickets &&
            state.AnomalousDamage.TryGetValue(req.InterceptAnomalousId, out damage))
        {
            var batches = new Dictionary<string, long>(state.QuickClears) { [batch] = damage };
            state = state with { QuickClears = batches };
            response.RewardList.AddRange(InterceptionMissionProgress.SaveAcceptedClear(
                user, state, daily.InterceptionTickets - req.Count, req.Count, batch,
                inventory => InterceptionRewards.Anomalous(inventory, req.InterceptAnomalousId, damage)));
            response.DamageDealt = damage;
            response.TodayRemainingTickets = daily.InterceptionTickets;
        }
        return response;
    }
}
