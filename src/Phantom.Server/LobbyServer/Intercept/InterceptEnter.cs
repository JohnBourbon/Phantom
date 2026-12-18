using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/enter")]
public class EnterInterceptData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterIntercept req = await ReadData<ReqEnterIntercept>();
        User user = GetUser();

        lock (user)
        {
            user.ResetDataIfNeeded();
            var daily = user.ResetableData;
            var state = daily.InterceptionAttempts;
            long enteredAt = req.AntiCheatAdditionalInfo?.ClientLocalTime ?? 0;
            if (daily.InterceptionTickets > 0 &&
                req.TeamNumber > 0 &&
                enteredAt > state.LastClosedNormalBattleAt &&
                (state.PendingNormalBattle is null || enteredAt > state.PendingNormalBattle.EnteredAt) &&
                IsConfiguredBoss(req.Intercept, req.InterceptId))
            {
                var battle = new PendingInterceptionBattle(req.Intercept, req.InterceptId, req.TeamNumber, enteredAt)
                {
                    Slots = InterceptionHistory.CaptureTeam(user, req.Intercept, req.TeamNumber)
                };
                var trigger = new TriggerModelNew
                {
                    UserId = user.ID,
                    Type = Trigger.InterceptStart,
                    Value = 1,
                    CreatedAt = TriggerModelNew.GetStoredTimestamp(DateTime.UtcNow)
                };
                JsonDb.SaveInterception(user, state with { PendingNormalBattle = battle },
                    daily.InterceptionTickets, triggers: [trigger]);
                MessengerMessageCreator.OnTriggerAdded(user, trigger, logToConsole: false);
            }
        }

        await WriteDataAsync(new ResEnterIntercept());
    }

    private static bool IsConfiguredBoss(int type, int id) => type switch
    {
        0 or 1 => GameData.Instance.InterceptNormal.TryGetValue(id, out var boss) && (int)boss.Type == type,
        2 => GameData.Instance.InterceptSpecial.ContainsKey(id),
        _ => false
    };
}
