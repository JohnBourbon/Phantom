namespace Phantom.Server.LobbyServer.Misc;

[GameRequest("/getserverinfo")]
public class GetServerInfo : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ResGetServerInfo r = new()
        {
            // todo: reimplement this as well
            // Keep match traffic on the same private VPS route as the lobby API.
            MatchUrl = "https://34-66-37-214.sslip.io:8445",
            WorldId = 84
        };

        await WriteDataAsync(r);
    }
}
