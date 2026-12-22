namespace Phantom.Server.LobbyServer.Event.StoryEvent;

[GameRequest("/event/storydungeon/enterstage")]
public class EnterEventStoryStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqEnterEventStage>();
        if (!EventBattle.Enter(GetUser(), req.EventId, req.StageId, req.TeamNumber))
        {
            ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        await WriteDataAsync(new ResEnterEventStage());
    }
}
