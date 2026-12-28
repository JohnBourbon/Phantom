using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/clear")]
public class ClearInterceptData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqClearIntercept req = await ReadData<ReqClearIntercept>();
        User user = GetUser();
        ResClearIntercept response;
        lock (user)
            response = ClearBattle(user, req);

        await WriteDataAsync(response);
    }

    private static ResClearIntercept ClearBattle(User user, ReqClearIntercept req)
    {
        user.ResetDataIfNeeded();
        var daily = user.ResetableData;
        var state = daily.InterceptionAttempts;
        ResClearIntercept response = new()
        {
            Intercept = req.Intercept,
            InterceptId = req.InterceptId,
            TicketCount = Math.Max(0, daily.InterceptionTickets),
            MaxTicketCount = JsonDb.Instance.MaxInterceptionCount,
            Reward = new NetInterceptSingleBattleReward { Reward = new(), BonusReward = new() }
        };

        string receiptKey = $"normal-clear:{InterceptionMissionProgress.FinishKey(req)}";
        if (state.RewardReceipts.ContainsKey(receiptKey))
        {
            response.Reward = InterceptionMissionProgress.ReadRewards(state, receiptKey)[0];
            return response;
        }

        long finishedAt = req.AntiCheatAdditionalInfo?.ClientLocalTime ?? 0;
        if (daily.InterceptionTickets <= 0 || req.Damage < 0 ||
            state.PendingNormalBattle is not { } battle ||
            req.Intercept != battle.Type || req.InterceptId != battle.BossId ||
            req.TeamNumber != battle.TeamNumber || finishedAt <= battle.EnteredAt)
            return response;

        var bestDamage = new Dictionary<string, long>(state.NormalDamage);
        if (req.Damage > 0)
        {
            string boss = InterceptionMissionProgress.NormalBossKey(battle.Type, battle.BossId);
            bestDamage[boss] = Math.Max(bestDamage.GetValueOrDefault(boss), req.Damage);
        }

        state = state with
        {
            PendingNormalBattle = null,
            LastClosedNormalBattleAt = finishedAt,
            NormalDamage = bestDamage
        };
        response.Reward = InterceptionMissionProgress.SaveAcceptedClear(
            user, state, daily.InterceptionTickets - 1, 1, receiptKey,
            inventory => InterceptionRewards.Regular(inventory, battle.Type, battle.BossId, req.Damage),
            ((InterceptType)battle.Type, battle.BossId, req.Damage),
            req.Damage > 0 ? InterceptionHistory.Append(user, battle, req) : null)[0];
        response.TicketCount = daily.InterceptionTickets;
        return response;
    }
}
