namespace Phantom.Server.LobbyServer.Event.StoryEvent;

[GameRequest("/event/storydungeon/fastclearstage")]
public class FastClearEventStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqFastClearEventStage>();
        var response = EventBattle.Complete(GetUser(), req.EventId, req.StageId, req.TeamNumber,
            1, req.ClearCount, true, req,
            (reward, bonus, first, left) => new ResFastClearEventStage { Reward = Merge(reward, first), BonusReward = bonus, RemainTicket = left },
            ctx?.Items["AuthenticatedPacketNonce"] as string, rejectInvalidClear: true);
        if (response == null)
        {
            ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        await WriteDataAsync(response);
    }

    private static NetRewardData Merge(NetRewardData reward, NetRewardData first)
    {
        reward.MergeFrom(first);
        return reward;
    }

}
