namespace Phantom.Server.LobbyServer.Event.StoryEvent;

[GameRequest("/event/challengestage/fastclear")]
public class FastClearChallengeEventStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqFastClearChallengeEventStage>();
        var response = EventBattle.Complete(GetUser(), req.EventId, req.StageId, req.TeamNumber,
            1, req.ClearCount, true, req,
            (reward, bonus, first, left) => new ResFastClearChallengeEventStage { Reward = reward, RemainTicket = left }, ctx?.Items["AuthenticatedPacketNonce"] as string);
        await WriteDataAsync(response!);
    }

}
