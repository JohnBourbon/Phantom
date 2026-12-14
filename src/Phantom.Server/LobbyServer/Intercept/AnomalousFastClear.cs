namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/Anomalous/FastClear")]
public class AnomalousFastClear : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFastClearInterceptAnomalous req = await ReadData<ReqFastClearInterceptAnomalous>();
        User user = GetUser();

        ResFastClearInterceptAnomalous response = new();

        // Each requested fast clear is a completed interception for shared daily,
        // weekly, and event mission progress.
        InterceptionMissionProgress.AddClearProgress(user, req.Count);

        await WriteDataAsync(response);
    }
}
