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

        if (!user.CompletedScenarios.Contains(req.ScenarioId))
            user.CompletedScenarios.Add(req.ScenarioId);

        if (GameData.Instance.ScenarioRewards.TryGetValue(req.ScenarioId, out ScenarioRewardsRecord? record))
        {
            response.Reward = RewardUtils.RegisterRewardsForUser(user, record.RewardId);
        }

        JsonDb.Save();

        await WriteDataAsync(response);
    }
}
