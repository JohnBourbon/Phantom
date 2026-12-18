using Phantom.Server.Database;
using Phantom.Server.Utils;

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
        if (user.ResetableData.InterceptionTickets <= 0)
        {
            return new()
            {
                Intercept = req.Intercept,
                InterceptId = req.InterceptId,
                TicketCount = 0,
                MaxTicketCount = JsonDb.Instance.MaxInterceptionCount
            };
        }

        InterceptionClearResult sRes = InterceptionHelper.Clear(user, req.Intercept, req.InterceptId, req.Damage);

        user.ResetableData.InterceptionTickets--;
        ResClearIntercept response = new()
        {
            Intercept = req.Intercept,
            InterceptId = req.InterceptId,
            TicketCount = user.ResetableData.InterceptionTickets,
            MaxTicketCount = JsonDb.Instance.MaxInterceptionCount,
            Reward = new NetInterceptSingleBattleReward
            {
                Reward = sRes.NormalReward,
                BonusReward = sRes.BonusReward
            }
        };

        bool qualified = req.Damage > 0;
        if (qualified)
        {
            var state = user.ResetableData.InterceptionAttempts;
            string boss = InterceptionMissionProgress.NormalBossKey(req.Intercept, req.InterceptId);
            state.NormalDamage[boss] = Math.Max(state.NormalDamage.GetValueOrDefault(boss), req.Damage);
        }

        InterceptionMissionProgress.AddClearProgress(
            user,
            count: 1,
            interceptType: req.Intercept,
            metClearCondition: qualified);

        JsonDb.Save();

        return response;
    }
}
