using log4net;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Event.StoryEvent;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/scenario/complete")]
public class CompleteEventScenario : LobbyMessage
{
    private static readonly ILog log = LogManager.GetLogger(typeof(CompleteEventScenario));

    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetEventScenarioComplete>();
        var user = GetUser();
        var response = new ResSetEventScenarioComplete { Reward = new NetRewardData() };
        lock (user)
        {
            if (IsEventScenario(user, req.EventId, req.ScenarioId))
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
                bool addedToEvent = !state.CompletedScenarios.Contains(req.ScenarioId);
                if (addedToEvent)
                    state.CompletedScenarios.Add(req.ScenarioId);
                if (!user.CompletedScenarios.Contains(req.ScenarioId)) user.CompletedScenarios.Add(req.ScenarioId);
                JsonDb.Save();
                if (addedToEvent)
                    log.Info($"[event-scenario] Recorded {req.ScenarioId} for event {req.EventId}");
            }
        }
        await WriteDataAsync(response);
    }

    private static bool IsEventScenario(User user, int eventId, string scenarioId)
    {
        if (string.IsNullOrWhiteSpace(scenarioId))
            return false;

        // The client reports these introductions under its entry event IDs.
        // Accept the exact pairs even when the loaded tables do not associate them.
        if ((eventId == 40127 && scenarioId == "event_acpuhohoholdit1_prologue") ||
            (eventId == 83601 && scenarioId == "d_contents_mechapatroldrift_01"))
            return true;

        var data = GameData.Instance;
        // These introductions are referenced by the event configuration and may have no matching dialog row.
        if (data.EventStoryTable.Values.Any(story => story.EventId == eventId && story.PrologueScenario == scenarioId) ||
            data.EventMPDManagerTable.Values.Any(mpd => mpd.EventId == eventId && mpd.OpenScenarioId == scenarioId))
            return true;

        if (data.eventManagers.ContainsKey(eventId) &&
            data.EventScenarioDialogTable.Values.Any(dialog => dialog.EventId == eventId &&
            (dialog.GroupId == scenarioId || dialog.Id == scenarioId)))
            return true;

        // The client reports battle scenes under the story event ID.
        if (!user.EventInfo.TryGetValue(eventId, out var state))
            return false;

        if (EventBattle.Resolve(eventId, state.ActiveStage, out _, out _, out var activeBattle) &&
            activeBattle.EnterScenario == scenarioId)
            return true;

        return state.ClearedStages.Append(state.LastStage).Distinct().Any(stageId =>
            EventBattle.Resolve(eventId, stageId, out _, out _, out var battle) &&
            (battle.EnterScenario == scenarioId || battle.ExitScenario == scenarioId));
    }
}
