using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Ranking;

[GameRequest("/ranking/alltoprank")]
public class GetTopRanks : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetAllTopRank>();
        var rankings = new ServerRankings(GameContext);
        var response = new ResGetAllTopRank();

        foreach (var type in Enum.GetValues<RankingType>())
        {
            if (type == RankingType.MuseumGroup)
            {
                foreach (var hall in GameData.Instance.MuseumGroupTable.Values.OrderBy(hall => hall.Order))
                {
                    var leader = rankings.GetLeader(type, hall.Id);
                    if (leader != null)
                        response.TopMuseumGroupRankingList.Add(new NetTopMuseumGroupRankingData()
                        {
                            Type = (int)type, ConditionId = hall.Id, Score = leader.Score, User = leader.User
                        });
                }
                continue;
            }

            var top = rankings.GetLeader(type);
            if (top == null)
                continue;

            if (type == RankingType.MuseumTotal)
                response.TopMuseumTotalRankingList.Add(new NetTopMuseumTotalRankingData() { Type = (int)type, Score = top.Score, User = top.User });
            else
                response.TopRankingList.Add(new NetTopRankingData() { Type = (int)type, Score = top.Score, User = top.User });
        }

        await WriteDataAsync(response);
    }
}
