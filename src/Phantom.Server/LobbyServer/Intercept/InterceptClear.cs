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

        if (user.ResetableData.InterceptionTickets == 0)
        {
            Logging.WriteLine("Attempted to clear interception when 0 tickets remain", LogType.WarningAntiCheat);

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

        user.AddTrigger(Data.Trigger.InterceptClear, 1);
        if (req.Damage > 0 && user.ResetableData.InterceptionTickets >= 0)
        {
            user.AddTrigger(req.Intercept is 0 or 1
                ? Data.Trigger.InterceptNormalClearWithCondition
                : Data.Trigger.InterceptSpecialClearWithCondition, 1);
        }

        JsonDb.Save();

        await WriteDataAsync(response);
    }
}
