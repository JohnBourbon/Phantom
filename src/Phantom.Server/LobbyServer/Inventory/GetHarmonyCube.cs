namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/getharmonycube")]
public class GetHarmonyCube : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetHarmonyCube>();
        User user = GetUser();

        ResGetHarmonyCube response = new();
        HarmonyCubeSnapshot.AddTo(user, response.HarmonyCubes, response.ArenaHarmonyCubes);

        await WriteDataAsync(response);
    }
}
