using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/shootingrange/v2/get")]
public class GetShootingRangeRanking : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetShootingRangeRankingV2>();
        GetUser();

        var response = new ResGetShootingRangeRankingV2();
        foreach (var range in GameData.Instance.ShootingRangeTable.Values
            .GroupBy(range => (range.ShootingRangeType, range.ShootingRangeBattleLengthType))
            .Select(group => group.First())
            .OrderBy(range => range.Id))
        {
            response.RankingList.Add(new NetShootingRangeRankingTotalData
            {
                ShootingRangeId = range.Id,
                UserGuildRanking = new NetShootingRangeRankingData()
            });
        }

        await WriteDataAsync(response);
    }
}
