namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/Anomalous/Finish")]
public class FinishAnomalousIntercept : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFinishInterceptAnomalous req = await ReadData<ReqFinishInterceptAnomalous>();
        User user = GetUser();

        ResFinishInterceptAnomalous response = new();

        // Anomalous Interception has no dedicated mission trigger in the protocol;
        // record successful clears through the shared interception trigger.
        if (req.DamageDealt > 0)
        {
            InterceptionMissionProgress.AddClearProgress(user, count: 1);
        }

        await WriteDataAsync(response);
    }
}
