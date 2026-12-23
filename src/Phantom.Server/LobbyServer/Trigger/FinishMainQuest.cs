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
        lock (user)
        {
            var completedQuest = CampaignStoryProgress.GetVerifiedQuestChain(user)
                .FirstOrDefault(quest => quest.Id == req.Tid);
            if (completedQuest == null)
            {
                ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            user.MainQuestData.TryAdd(completedQuest.Id, false);

            if (completedQuest.Category == Category.CampaignClear &&
                completedQuest.ConditionId is { Count: > 0 } conditions)
            {
                foreach (var condition in conditions)
                {
                    int stageId = condition.ConditionId;
                    if (user.IsStageCompleted(stageId) && !HasTrigger(user, Trigger.CampaignClear, stageId))
                        user.AddTrigger(Trigger.CampaignClear, 1, stageId);
                }
            }

            if (!HasTrigger(user, Trigger.MainQuestClear, completedQuest.Id))
                user.AddTrigger(Trigger.MainQuestClear, 1, completedQuest.Id);

            JsonDb.Save();
        }
        ResFinMainQuest response = new();
        await WriteDataAsync(response);
    }

    private bool HasTrigger(User user, Trigger type, int conditionId) =>
        GameContext.Triggers.Any(t => t.UserId == user.ID && t.Type == type && t.ConditionId == conditionId);
}
