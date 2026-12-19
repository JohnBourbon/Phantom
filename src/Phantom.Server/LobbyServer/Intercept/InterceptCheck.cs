namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/check")]
public class CheckClearInterceptToday : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqCheckClearInterceptToday req = await ReadData<ReqCheckClearInterceptToday>();
        User user = GetUser();
        long damage;
        lock (user)
        {
            user.ResetDataIfNeeded();
            damage = user.ResetableData.InterceptionAttempts.NormalDamage.GetValueOrDefault(
                InterceptionMissionProgress.NormalBossKey(req.InterceptType, req.InterceptId));
        }

        ResCheckClearInterceptToday response = new()
        {
            Clear = damage > 0,
            Damage = damage
        };

        await WriteDataAsync(response);
    }
}
