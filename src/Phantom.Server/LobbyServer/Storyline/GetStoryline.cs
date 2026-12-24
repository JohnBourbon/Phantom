using Phantom.Server.Data;
using Phantom.Server.LobbyServer.Event.StoryEvent;

namespace Phantom.Server.LobbyServer.Storyline;

[GameRequest("/storyline/get")]
public class GetStoryline : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetStorylineData req = await ReadData<ReqGetStorylineData>();

        ResGetStorylineData response = new();
        User user = GetUser();

        var data = GameData.Instance;
        var eventIds = req.EventIdList.ToHashSet();
        foreach (var record in data.eventManagers.Values)
        {
            if (req.EventIdList.Contains(record.ParentsEventId) || req.EventIdList.Contains(record.SetField))
                eventIds.Add(record.Id);
        }

        lock (user)
        {
            var scenarios = new HashSet<string>(StringComparer.Ordinal);
            foreach (var eventId in eventIds)
            {
                if (!user.EventInfo.TryGetValue(eventId, out var state))
                    continue;

                foreach (var scenario in state.CompletedScenarios)
                    AddScenario(scenario);

                // Recovery for saves that recorded the battle clear but lack its story records.
                foreach (var stageId in state.ClearedStages.Append(state.LastStage).Distinct())
                {
                    if (!EventBattle.Resolve(eventId, stageId, out _, out _, out var battle))
                        continue;

                    AddScenario(battle.EnterScenario);
                    AddScenario(battle.ExitScenario);
                }
            }

            // Some completed event scenes were stored only in the global scenario list.
            var completed = user.CompletedScenarios.ToHashSet(StringComparer.Ordinal);
            foreach (var dialog in data.EventScenarioDialogTable.Values)
            {
                if (eventIds.Contains(dialog.EventId) &&
                    (completed.Contains(dialog.Id ?? "") || completed.Contains(dialog.GroupId ?? "")))
                    AddScenario(dialog.GroupId ?? dialog.Id);
            }

            response.ScenarioGroupIdList.AddRange(scenarios);

            void AddScenario(string? scenario)
            {
                if (string.IsNullOrWhiteSpace(scenario))
                    return;

                if (data.EventScenarioDialogTable.TryGetValue(scenario, out var dialog) &&
                    !string.IsNullOrWhiteSpace(dialog.GroupId))
                    scenario = dialog.GroupId;

                scenarios.Add(scenario);
            }
        }

        await WriteDataAsync(response);
    }
}
