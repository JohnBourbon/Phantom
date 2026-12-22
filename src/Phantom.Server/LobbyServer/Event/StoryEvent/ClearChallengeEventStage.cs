namespace Phantom.Server.LobbyServer.Event.StoryEvent;

[GameRequest("/event/challengestage/clear")]
public class ClearChallengeEventStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqClearChallengeEventStage>();
        var response = EventBattle.Complete(GetUser(), req.EventId, req.StageId, req.TeamNumber,
            req.BattleResult, 1, false, req,
            (reward, bonus, first, left) => new ResClearChallengeEventStage { Reward = reward, FirstClearReward = first, RemainTicket = left });
        await WriteDataAsync(response!);
    }

}
