using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.TriggerController;

[GameRequest("/trigger/obtainmainquestreward")]
public class ObtainMainQuestReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainMainQuestReward req = await ReadData<ReqObtainMainQuestReward>();
        User user = GetUser();

        ResObtainMainQuestReward response = new();
        List<NetRewardData> rewards = [];

        lock (user)
        {
            foreach (var item in CampaignStoryProgress.GetVisibleMainQuests(user).ToArray())
            {
                if (!item.Value && req.TidList.Contains(item.Key))
                {
                    MainQuestRecord questInfo = GameData.Instance.GetMainQuestByTableId(item.Key);
                    RewardRecord reward = GameData.Instance.GetRewardTableEntry(questInfo.RewardId) ??
                        throw new Exception("failed to lookup reward Id " + questInfo.RewardId);
                    rewards.Add(RewardUtils.RegisterRewardsForUser(user, reward));
                    user.MainQuestData[item.Key] = true;
                }
            }

            response.Reward = NetUtils.MergeRewards(rewards, user);
            if (rewards.Count > 0)
                JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
