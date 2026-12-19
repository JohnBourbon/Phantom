using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/scenario/complete")]
public class CompleteEventScenario : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetEventScenarioComplete>();
        var user = GetUser();
        var response = new ResSetEventScenarioComplete { Reward = new NetRewardData() };
        lock (user)
        {
            if (GameData.Instance.eventManagers.ContainsKey(req.EventId) &&
                !string.IsNullOrWhiteSpace(req.ScenarioId) &&
                GameData.Instance.EventScenarioDialogTable.Values.Any(dialog => dialog.EventId == req.EventId &&
                    (dialog.GroupId == req.ScenarioId || dialog.Id == req.ScenarioId)))
            {
                if (!user.EventInfo.TryGetValue(req.EventId, out var state))
                    user.EventInfo[req.EventId] = state = new EventData();
                bool completed = user.CompletedScenarios.Contains(req.ScenarioId) || state.CompletedScenarios.Contains(req.ScenarioId) ||
                    user.EventInfo.Values.Any(x => x.CompletedScenarios.Contains(req.ScenarioId));
                if (!completed)
                {
                    if (GameData.Instance.ScenarioRewards.TryGetValue(req.ScenarioId, out var record))
                        response.Reward = RewardUtils.RegisterRewardsForUser(user, record.RewardId);
                }
                if (!state.CompletedScenarios.Contains(req.ScenarioId))
                    state.CompletedScenarios.Add(req.ScenarioId);
                if (!user.CompletedScenarios.Contains(req.ScenarioId)) user.CompletedScenarios.Add(req.ScenarioId);
                JsonDb.Save();
            }
        }
        await WriteDataAsync(response);
    }
}
