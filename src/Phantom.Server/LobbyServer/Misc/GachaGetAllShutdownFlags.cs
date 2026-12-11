using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Misc;

[GameRequest("/shutdownflags/gacha/getall")]
public class GachaGetAllShutdownFlags : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGachaGetAllShutdownFlags req = await ReadData<ReqGachaGetAllShutdownFlags>();
        User user = GetUser();

        ResGachaGetAllShutdownFlags response = new();
        if (user.GetGachaCountForType(GachaPremiumType.GachaTutorial) > 0)
            response.Unavailables.Add(3);
              
        // TODO: Validate response from real server and pull info from user info
        await WriteDataAsync(response);
    }
}
