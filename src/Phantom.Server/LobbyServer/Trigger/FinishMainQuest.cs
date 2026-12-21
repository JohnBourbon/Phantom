using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.TriggerController;

[GameRequest("/Trigger/FinMainQuest")]
public class FinishMainQuest : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFinMainQuest req = await ReadData<ReqFinMainQuest>();
        User user = GetUser();
        if (GameData.Instance.QuestDataRecords.TryGetValue(req.Tid, out var completedQuest))
        {
            lock (user)
            {
                user.MainQuestData.TryAdd(completedQuest.Id, false);

                if (completedQuest.Category == Category.CampaignClear &&
                    completedQuest.ConditionId is { Count: > 0 } conditions)
                {
                    int stageId = conditions[0].ConditionId;
                    if (user.IsStageCompleted(stageId) && !HasTrigger(user, Trigger.CampaignClear, stageId))
                        user.AddTrigger(Trigger.CampaignClear, 1, stageId);
                }

                if (!HasTrigger(user, Trigger.MainQuestClear, completedQuest.Id))
                    user.AddTrigger(Trigger.MainQuestClear, 1, completedQuest.Id);

                JsonDb.Save();
            }
        }
        ResFinMainQuest response = new();
        await WriteDataAsync(response);
    }

    private bool HasTrigger(User user, Trigger type, int conditionId) =>
        GameContext.Triggers.Any(t => t.UserId == user.ID && t.Type == type && t.ConditionId == conditionId);
}
