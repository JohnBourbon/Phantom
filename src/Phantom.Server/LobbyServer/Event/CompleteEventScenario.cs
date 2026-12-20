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
            if (IsEventScenario(req.EventId, req.ScenarioId))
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

    private static bool IsEventScenario(int eventId, string scenarioId)
    {
        if (string.IsNullOrWhiteSpace(scenarioId))
            return false;

        var data = GameData.Instance;
        // These introductions are referenced by the event configuration and may have no matching dialog row.
        if (data.EventStoryTable.Values.Any(story => story.EventId == eventId && story.PrologueScenario == scenarioId) ||
            data.EventMPDManagerTable.Values.Any(mpd => mpd.EventId == eventId && mpd.OpenScenarioId == scenarioId))
            return true;

        return data.eventManagers.ContainsKey(eventId) &&
            data.EventScenarioDialogTable.Values.Any(dialog => dialog.EventId == eventId &&
                (dialog.GroupId == scenarioId || dialog.Id == scenarioId));
    }
}
