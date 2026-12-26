using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/practice/clear", "/intercept/Practice/Clear", "/intercept/clearpractice", "/intercept/ClearPractice")]
public class InterceptClearPractice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqClearInterceptPractice>();
        var user = GetUser();
        ResClearInterceptPractice response;
        lock (user)
        {
            user.ResetDataIfNeeded();
            response = new()
            {
                Intercept = request.Intercept,
                InterceptId = request.InterceptId,
                TicketCount = user.ResetableData.InterceptionTickets,
                MaxTicketCount = JsonDb.Instance.MaxInterceptionCount
            };
        }
        await WriteDataAsync(response);
    }
}
