using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/fastclear")]
public class FastClearInterceptData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFastClearIntercept req = await ReadData<ReqFastClearIntercept>();
        var user = GetUser();

        ResFastClearIntercept response = new()
        {
            TicketCount = user.ResetableData.InterceptionTickets,
            MaxTicketCount = JsonDb.Instance.MaxInterceptionCount,
            Damage = 0
        };

        // Quick Battle represents completed interception clears. The client sends
        // the number of selected clears in Count, so record that amount for mission
        // triggers just as the regular /intercept/clear route does.
        InterceptionMissionProgress.AddClearProgress(user, req.Count, req.Intercept);

        await WriteDataAsync(response);
    }
}
