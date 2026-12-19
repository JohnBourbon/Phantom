using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/infracore/reward")]
public class ObtainInfracoreReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainInfraCoreReward req = await ReadData<ReqObtainInfraCoreReward>();
        ResObtainInfraCoreReward response = new();

        User user = GetUser();

        lock (user)
        {
            var rewards = new List<NetRewardData>();
            foreach (var grade in user.GetPendingInfraCoreRewards().ToArray())
            {
                if (user.InfraCoreRewardReceived.GetValueOrDefault(grade.Grade) ||
                    GameData.Instance.GetRewardTableEntry(grade.RewardId) is not { } reward)
                    continue;

                rewards.Add(RewardUtils.RegisterRewardsForUser(user, reward));
                user.InfraCoreRewardReceived[grade.Grade] = true;
            }

            if (rewards.Count > 0)
            {
                response.Reward = rewards.Count == 1 ? rewards[0] : NetUtils.MergeRewards(rewards, user);
                JsonDb.Save();
            }
        }

        await WriteDataAsync(response);
    }
}