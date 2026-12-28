using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/Anomalous/FastClear")]
public class AnomalousFastClear : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFastClearInterceptAnomalous req = await ReadData<ReqFastClearInterceptAnomalous>();
        User user = GetUser();
        var packetNonce = ctx?.Items["AuthenticatedPacketNonce"] as string;

        ResFastClearInterceptAnomalous response;
        lock (user)
            response = ClearBatch(user, req, packetNonce);
        await WriteDataAsync(response);
    }

    private static ResFastClearInterceptAnomalous ClearBatch(User user, ReqFastClearInterceptAnomalous req, string? packetNonce)
    {
        user.ResetDataIfNeeded();
        var daily = user.ResetableData;
        var state = daily.InterceptionAttempts;
        string batch = InterceptionMissionProgress.QuickClearKey("anomalous", packetNonce);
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
                inventory => InterceptionRewards.Anomalous(inventory, req.InterceptAnomalousId, damage),
                (InterceptType.InterceptAnomalous, req.InterceptAnomalousId, damage)));
            response.DamageDealt = damage;
            response.TodayRemainingTickets = daily.InterceptionTickets;
        }
        return response;
    }
}
