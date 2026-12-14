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
        if (!state.QuickClears.TryGetValue(batch, out long damage) &&
            req.Count > 0 && req.Count <= state.AnomalousTickets &&
            state.AnomalousDamage.TryGetValue(req.InterceptAnomalousId, out damage))
        {
            var batches = new Dictionary<string, long>(state.QuickClears) { [batch] = damage };
            state = state with { AnomalousTickets = state.AnomalousTickets - req.Count, QuickClears = batches };
            InterceptionMissionProgress.SaveAcceptedClear(user, state, daily.InterceptionTickets, req.Count);
        }
        return new()
        {
            DamageDealt = state.QuickClears.GetValueOrDefault(batch),
            TodayRemainingTickets = state.AnomalousTickets,
            MaxTicketCount = InterceptionAttemptState.MaxAnomalousTickets
        };
    }
}
