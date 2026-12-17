using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Sidestory;

[GameRequest("/eventfield/sidestory/recommendation/reddot")]
public class GetRecommendationRedDot : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSideStoryRecommendationReddotData>();
        var user = GetUser();
        bool available = GameData.Instance.SideStoryRecommendationTable.TryGetValue(
            req.SideStoryRecommendationTableId, out var record) &&
            user.CompletedSideStoryStages.Contains(record.ConditionId) &&
            !user.ClaimedSideStoryRecommendations.Contains(record.Id);
        await WriteDataAsync(new ResSideStoryRecommendationReddotData { HasObtainableReward = available });
    }
}
