namespace Phantom.Server.LobbyServer.Ranking;

[GameRequest("/ranking/rankachievementtop")]
public class GetRankAchieventTop : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetRankAchievementTop>();
        var result = RankingFrameRewards.Update(GetUser(), new ServerRankings(GameContext));
        ResGetRankAchievementTop response = new();
        response.TriggerList.AddRange(result.Progress);
        await WriteDataAsync(response);
    }
}
