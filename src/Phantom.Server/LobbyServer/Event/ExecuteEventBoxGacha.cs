namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/boxgacha/execute")]
public class ExecuteEventBoxGacha : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqExecuteEventBoxGacha>();
        await WriteDataAsync(BoxGacha.Execute(GetUser(), req.EventId, req.CurrentCount));
    }
}
