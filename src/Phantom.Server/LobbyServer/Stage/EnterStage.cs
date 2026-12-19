using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Team;

namespace Phantom.Server.LobbyServer.Stage;

[GameRequest("/stage/enterstage")]
public class EnterStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterStage req = await ReadData<ReqEnterStage>();
        User user = GetUser();

        ResEnterStage response = new();

        CampaignStageRecord clearedStage = GameData.Instance.GetStageData(req.StageId) ?? throw new Exception("cleared stage cannot be null");
        string map = GameData.Instance.GetMapIdFromChapter(clearedStage.ChapterId, clearedStage.ChapterMod);
        lock (user)
        {
            if (!SupportCharacterUsage.TryConsume(user, TeamType.Default, req.StageId, req.TeamNumber,
                req.AntiCheatAdditionalInfo?.ClientLocalTime ?? 0, out _))
            {
                ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            if (clearedStage.StageCategory == StageCategory.Boss)
            {
                // When entering a boss stage, unlock boss information in campaign.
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
