using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/User/SetScenarioComplete")]
public class SetScenarioCompleted : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSetScenarioComplete req = await ReadData<ReqSetScenarioComplete>();
        User user = GetUser();

        ResSetScenarioComplete response = new()
        {
            Reward = new NetRewardData()
        };

        lock (user)
        {
        bool alreadyCompleted = user.CompletedScenarios.Contains(req.ScenarioId);
        if (!alreadyCompleted)
            user.CompletedScenarios.Add(req.ScenarioId);

        if (!alreadyCompleted && GameData.Instance.ScenarioRewards.TryGetValue(req.ScenarioId, out ScenarioRewardsRecord? record))
        {
            response.Reward = RewardUtils.RegisterRewardsForUser(user, record.RewardId);
        }

        JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
