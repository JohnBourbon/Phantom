using Phantom.Server.LobbyServer.Shop.InApp;

namespace Phantom.Server.LobbyServer.Misc;

[GameRequest("/useronlinestatelog")]
public class GetUserOnlineStateLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqUserOnlineStateLog req = await ReadData<ReqUserOnlineStateLog>();
        User user = GetUser();

        ResUserOnlineStateLog response = new();
        user.LastLogin = DateTime.UtcNow;
        NewbiePackages.RecordAttendance(user, user.LastLogin);
        await WriteDataAsync(response);
    }
}
