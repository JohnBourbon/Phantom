namespace Phantom.Server.LobbyServer.Misc;

[GameRequest("/getserverinfo")]
public class GetServerInfo : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ResGetServerInfo r = new()
        {
            // The co-op match API (MatchService) is served by this same server.
            MatchUrl = "https://global-lobby.nikke-kr.com",
            WorldId = 84
        };

        await WriteDataAsync(r);
    }
}
