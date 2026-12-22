using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Field;

[GameRequest("/eventfield/sidestory/recommendation/obtainreward")]
public class RecommendationObtainreward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqObtainSideStoryRecommendationReward>();
        var user = GetUser();
        var response = new ResObtainSideStoryRecommendationReward { Reward = new NetRewardData() };
        lock (user)
        {
            var data = GameData.Instance;
            if (data.EventFieldTable.TryGetValue(req.EventFieldId, out var field) &&
                field.SideStoryRecommendationId == req.SideStoryRecommendationTableId &&
                data.SideStoryRecommendationTable.TryGetValue(req.SideStoryRecommendationTableId, out var record) &&
                user.CompletedSideStoryStages.Contains(record.ConditionId) &&
                !user.ClaimedSideStoryRecommendations.Contains(record.Id) &&
                data.GetRewardTableEntry(record.RewardId) != null)
            {
                response.Reward = RewardUtils.RegisterRewardsForUser(user, record.RewardId);
                user.ClaimedSideStoryRecommendations.Add(record.Id);
                JsonDb.Save();
            }
        }
        await WriteDataAsync(response);
    }
}
