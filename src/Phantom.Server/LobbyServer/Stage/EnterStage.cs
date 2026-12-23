using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Team;
using Phantom.Server.LobbyServer.TriggerController;

namespace Phantom.Server.LobbyServer.Stage;

[GameRequest("/stage/enterstage")]
public class EnterStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterStage req = await ReadData<ReqEnterStage>();
        User user = GetUser();

        ResEnterStage response = new();

        lock (user)
        {
            if (!GameData.Instance.StageDataRecords.TryGetValue(req.StageId, out var stage) ||
                !CampaignStoryProgress.MeetsStageEntryCondition(user, stage))
            {
                ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            if (!SupportCharacterUsage.TryConsume(user, TeamType.Default, req.StageId, req.TeamNumber,
                req.AntiCheatAdditionalInfo?.ClientLocalTime ?? 0, out _))
            {
                ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            if (stage.StageCategory == StageCategory.Boss)
            {
                // When entering a boss stage, unlock boss information in campaign.
                string map = GameData.Instance.GetMapIdFromChapter(stage.ChapterId, stage.ChapterMod);
                if (!user.FieldInfoNew.ContainsKey(map))
                    user.FieldInfoNew.Add(map, new FieldInfoNew());

                if (user.FieldInfoNew.TryGetValue(map, out FieldInfoNew? info))
                    info.BossEntered = true;
            }

            user.AddTrigger(Trigger.CampaignStart, 1, req.StageId);
            if (req.TeamNumber >= 1)
                user.SetLastContentsTeamNumber((int)TeamType.Default, req.TeamNumber);

            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
