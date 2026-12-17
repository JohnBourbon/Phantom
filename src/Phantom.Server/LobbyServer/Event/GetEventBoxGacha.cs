namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/boxgacha/get")]
public class GetEventBoxGacha : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetEventBoxGacha>();
        await WriteDataAsync(BoxGacha.Get(GetUser(), req.EventId));
    }
}
