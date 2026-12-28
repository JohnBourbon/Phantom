using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/fastclear")]
public class FastClearInterceptData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFastClearIntercept req = await ReadData<ReqFastClearIntercept>();
        var user = GetUser();
        var packetNonce = ctx?.Items["AuthenticatedPacketNonce"] as string;

        ResFastClearIntercept response;
        lock (user)
            response = ClearBatch(user, req, packetNonce);

        await WriteDataAsync(response);
    }

    private static ResFastClearIntercept ClearBatch(User user, ReqFastClearIntercept req, string? packetNonce)
    {
        user.ResetDataIfNeeded();
        var daily = user.ResetableData;
        var state = daily.InterceptionAttempts;
        string boss = InterceptionMissionProgress.NormalBossKey(req.Intercept, req.InterceptId);
        string batch = InterceptionMissionProgress.QuickClearKey("normal", packetNonce);
        var response = new ResFastClearIntercept
        {
            TicketCount = daily.InterceptionTickets,
            MaxTicketCount = JsonDb.Instance.MaxInterceptionCount,
            Result = FastClearResult.NoRecordToday
        };

        if (req.Intercept is < 0 or > 2)
            return response;
        if (!state.QuickClears.TryGetValue(batch, out long damage))
        {
            if (req.Count <= 0 || req.Count > daily.InterceptionTickets ||
                !state.NormalDamage.TryGetValue(boss, out damage))
                return response;

            var batches = new Dictionary<string, long>(state.QuickClears) { [batch] = damage };
            response.RewardList.AddRange(InterceptionMissionProgress.SaveAcceptedClear(
                user, state with { QuickClears = batches }, daily.InterceptionTickets - req.Count, req.Count,
                batch, inventory => InterceptionRewards.Regular(inventory, req.Intercept, req.InterceptId, damage),
                ((InterceptType)req.Intercept, req.InterceptId, damage)));
        }
        else
        {
            response.RewardList.AddRange(InterceptionMissionProgress.ReadRewards(state, batch));
        }
        response.Result = FastClearResult.Success;
        response.Damage = damage;
        response.TicketCount = daily.InterceptionTickets;
        return response;
    }
}
