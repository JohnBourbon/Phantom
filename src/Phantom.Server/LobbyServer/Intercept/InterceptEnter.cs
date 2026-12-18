namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/enter")]
public class EnterInterceptData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterIntercept req = await ReadData<ReqEnterIntercept>();
        User user = GetUser();

        ResEnterIntercept response = new();

        lock (user)
        {
            user.ResetDataIfNeeded();
            if (user.ResetableData.InterceptionTickets > 0)
                user.AddTrigger(Data.Trigger.InterceptStart, 1);
        }

        await WriteDataAsync(response);
    }
}
