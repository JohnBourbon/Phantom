using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Ranking;

[GameRequest("/ranking/getlist")]
public class GetRankingList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetRankingList>();
        var (top, user) = new ServerRankings(GameContext).GetList((RankingType)request.Type, GetUser());
        var response = new ResGetRankingList { User = user };
        response.RankingList.AddRange(top);
        await WriteDataAsync(response);
    }
}

[GameRequest("/ranking/get/museumtotal/rankinglist")]
public class GetMuseumTotalRankingList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetMuseumTotalRankingList>();
        var (top, user) = new ServerRankings(GameContext).GetList(RankingType.MuseumTotal, GetUser());
        var response = new ResGetMuseumTotalRankingList { User = user };
        response.RankingList.AddRange(top);
        await WriteDataAsync(response);
    }
}

[GameRequest("/ranking/get/museumgroup/rankinglist")]
public class GetMuseumGroupRankingList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetMuseumGroupRankingList>();
        var (top, user) = new ServerRankings(GameContext).GetList(RankingType.MuseumGroup, GetUser(), request.ConditionId);
        var response = new ResGetMuseumGroupRankingList { User = user };
        response.RankingList.AddRange(top);
        await WriteDataAsync(response);
    }
}
