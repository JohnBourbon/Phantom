using Phantom.Server.Data;
using Phantom.Server.LobbyServer.TriggerController;

namespace Phantom.Server.LobbyServer.Stage;

[GameRequest("/stage/fastclearstage")]
public class FastClear : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFastClearCampaignStage req = await ReadData<ReqFastClearCampaignStage>();

        User user = GetUser();

        ResClearStage rsp;
        lock (user)
        {
            if (!GameData.Instance.StageDataRecords.TryGetValue(req.CampaignStageId, out var stage) ||
                !CampaignStoryProgress.MeetsStageEntryCondition(user, stage))
            {
                ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            rsp = ClearStage.CompleteStage(user, req.CampaignStageId);
        }

        ResFastClearCampaignStage response = new()
        {
            OutpostBattle = rsp.OutpostBattle,
            OutpostBattleLevelReward = rsp.OutpostBattleLevelReward,
            StageClearReward = rsp.StageClearReward,
            UserLevelUpReward = rsp.UserLevelUpReward
        };

        if (rsp.OutpostTimeRewardBuff != null)
        {
            response.OutpostTimeRewardBuff = new();
            response.OutpostTimeRewardBuff.TimeRewardBuffs.AddRange(rsp.OutpostTimeRewardBuff.TimeRewardBuffs);
        }

        await WriteDataAsync(response);
    }
}
