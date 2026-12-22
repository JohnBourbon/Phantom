namespace Phantom.Server.LobbyServer.Ranking;

[GameRequest("/ranking/updateserverreward")]
public class UpdateServerReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqUpdateRankingServerReward>();
        var result = RankingFrameRewards.Update(GetUser(), new ServerRankings(GameContext));
        await WriteDataAsync(new ResUpdateRankingServerReward { HasNewReward = result.MailedReward });
    }
}
