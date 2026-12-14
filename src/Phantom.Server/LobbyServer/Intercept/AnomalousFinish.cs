using Phantom.Server.Models;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/Anomalous/Finish")]
public class FinishAnomalousIntercept : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFinishInterceptAnomalous req = await ReadData<ReqFinishInterceptAnomalous>();
        User user = GetUser();

        ResFinishInterceptAnomalous response;
        lock (user)
            response = FinishBattle(user, req);
        await WriteDataAsync(response);
    }

    private static ResFinishInterceptAnomalous FinishBattle(User user, ReqFinishInterceptAnomalous req)
    {
        user.ResetDataIfNeeded();
        var daily = user.ResetableData;
        var state = daily.InterceptionAttempts;
        long finishedAt = req.AntiCheatBattleTLogAdditionalInfo?.ClientLocalTime ?? 0;
        string finish = InterceptionMissionProgress.FinishKey(req);
        string receiptKey = $"anomalous-finish:{finish}";
        NetInterceptSingleBattleReward? reward = null;
        if (state.AnomalousFinishes.Contains(finish))
        {
            reward = InterceptionMissionProgress.ReadRewards(state, receiptKey).FirstOrDefault();
        }
        else if (state.AnomalousTickets > 0 && req.DamageDealt > 0 &&
            req.InterceptAnomalousId > 0 && state.PendingAnomalousBoss == req.InterceptAnomalousId &&
            (finishedAt == 0 || finishedAt >= state.PendingAnomalousEnteredAt))
        {
            var damage = new Dictionary<int, long>(state.AnomalousDamage);
            damage[req.InterceptAnomalousId] = Math.Max(damage.GetValueOrDefault(req.InterceptAnomalousId), req.DamageDealt);
            state = state with
            {
                AnomalousTickets = state.AnomalousTickets - 1,
                AnomalousDamage = damage,
                AnomalousFinishes = [.. state.AnomalousFinishes, finish],
                LastFinishedAnomalousEnteredAt = Math.Max(state.LastFinishedAnomalousEnteredAt, state.PendingAnomalousEnteredAt),
                PendingAnomalousBoss = 0,
                PendingAnomalousEnteredAt = 0
            };
            reward = InterceptionMissionProgress.SaveAcceptedClear(
                user, state, daily.InterceptionTickets, 1, receiptKey,
                inventory => InterceptionRewards.Anomalous(inventory, req.InterceptAnomalousId, req.DamageDealt))[0];
        }

        return new()
        {
            TodayRemainingTickets = state.AnomalousTickets,
            MaxTicketCount = InterceptionAttemptState.MaxAnomalousTickets,
            Reward = reward
        };
    }
}
