namespace Phantom.Server.LobbyServer.Event.StoryEvent;

[GameRequest("/event/storydungeon/clearstage")]
public class ClearEventStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqClearEventStage>();
        var response = EventBattle.Complete(GetUser(), req.EventId, req.StageId, req.TeamNumber,
            req.BattleResult, 1, false, req,
            (reward, bonus, first, left) => new ResClearEventStage { Reward = Merge(reward, first), BonusReward = bonus, RemainTicket = left });
        await WriteDataAsync(response!);
    }

    private static NetRewardData Merge(NetRewardData reward, NetRewardData first)
    {
        reward.MergeFrom(first);
        return reward;
    }

}
