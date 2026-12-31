using Phantom.Server.Data;
using Phantom.Server.LobbyServer.Event.StoryEvent;

namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/scenario/exist")]
public class CheckScenarioExists : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqExistEventScenario req = await ReadData<ReqExistEventScenario>();

        var user = GetUser();
        var data = GameData.Instance;
        var family = req.EventId > 0 ? EventHelper.GetEventFamilyIds(data, req.EventId) : null;
        var response = new ResExistEventScenario();

        lock (user)
        {
            var completed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var scenario in user.CompletedScenarios)
                AddScenario(scenario);

            foreach (var (eventId, state) in user.EventInfo)
            {
                if (family != null && !family.Contains(eventId))
                    continue;

                foreach (var scenario in state.CompletedScenarios)
                    AddScenario(scenario);

                // Older saves can have a stage clear without its scene completion records.
                foreach (var stageId in state.ClearedStages.Append(state.LastStage).Distinct())
                {
                    if (!EventBattle.Resolve(eventId, stageId, out _, out _, out var battle))
                        continue;
                    AddScenario(battle.EnterScenario);
                    AddScenario(battle.ExitScenario);
                }
            }

            response.ExistGroupIds.AddRange(req.ScenarioGroupIds.Where(completed.Contains).Distinct());

            void AddScenario(string? scenario)
            {
                if (string.IsNullOrWhiteSpace(scenario))
                    return;
                completed.Add(scenario);
                if (data.EventScenarioDialogTable.TryGetValue(scenario, out var dialog) &&
                    !string.IsNullOrWhiteSpace(dialog.GroupId))
                    completed.Add(dialog.GroupId);
            }
        }

        await WriteDataAsync(response);
    }
}
