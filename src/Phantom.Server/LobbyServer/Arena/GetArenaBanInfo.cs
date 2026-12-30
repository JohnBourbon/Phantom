namespace Phantom.Server.LobbyServer.Arena;

[GameRequest("/arena/getbaninfo")]
public class GetArenaBanInfo : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetArenaBanInfo>();
        _ = GetUser();
        await WriteDataAsync(new ResGetArenaBanInfo());
    }
}
