namespace Phantom.Server.LobbyServer.Event.StoryEvent;

[GameRequest("/event/challengestage/enter")]
public class EnterChallengeEventStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqEnterChallengeEventStage>();
        if (!EventBattle.Enter(GetUser(), req.EventId, req.StageId, req.TeamNumber))
        {
            ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        await WriteDataAsync(new ResEnterChallengeEventStage());
    }
}
