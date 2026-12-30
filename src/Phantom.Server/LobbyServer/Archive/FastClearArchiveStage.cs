using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Archive;

[GameRequest("/archive/storydungeon/fastclearstage")]
public class FastClearArchiveStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqFastClearArchiveStage>();
        var user = GetUser();
        ResFastClearArchiveStage? response;
        lock (user)
            response = Complete(user, request, ctx?.Items["AuthenticatedPacketNonce"] as string);

        if (response == null)
        {
            ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await WriteDataAsync(response);
    }

    private static ResFastClearArchiveStage? Complete(User user, ReqFastClearArchiveStage request, string? packetNonce)
    {
        var data = GameData.Instance;
        if (request.TeamNumber <= 0 || !user.EventInfo.TryGetValue(request.EventId, out var state) ||
            !data.archiveEventDungeonStageRecords.TryGetValue(request.StageId, out var stage) ||
            stage.StageContentsType != EventDungeonContentsType.SpotBattle ||
            !data.ArchiveEventDungeonSpotBattleRecords.TryGetValue(stage.StageId, out var battle))
            return null;

        var difficulty = ArchiveDungeonProgress.GetDifficulties(request.EventId)
            .FirstOrDefault(entry => entry.StageGroup == stage.Group);
        if (difficulty == null || (!battle.IsUseQuickBattle && battle.QuickBattleType == QuickBattleType.None))
            return null;

        int day = user.GetDateDay();
        string? receiptKey = packetNonce == null ? null : $"archive:{packetNonce}";
        if (receiptKey != null && state.FastClearReceiptDay == day &&
            state.FastClearReceipts.TryGetValue(receiptKey, out var saved))
            return ResFastClearArchiveStage.Parser.ParseFrom(Convert.FromBase64String(saved));

        bool alreadyCleared = ArchiveDungeonProgress.HasCleared(state, stage);
        if (alreadyCleared ? !stage.IsRepeatClear : battle.QuickBattleType == QuickBattleType.StageClear)
            return null;

        bool IsOpen(EventDungeonOpenCondition type, int value) =>
            type != EventDungeonOpenCondition.EventDungeonStageClear ||
            (data.archiveEventDungeonStageRecords.TryGetValue(value, out var prerequisite) &&
                ArchiveDungeonProgress.HasCleared(state, prerequisite));

        if (!alreadyCleared && (!IsOpen(difficulty.OpenConditionType, difficulty.OpenConditionValue) ||
            battle.OpenConditionList?.Any(condition => !IsOpen(condition.OpenConditionType, condition.OpenConditionValue)) == true))
            return null;

        // Even a rewardless archive clear needs the reward message for the client.
        var reward = new NetRewardData { PassPoint = new() };
        int[] rewardIds = alreadyCleared ? [battle.ClearRewardId] : [battle.FirstClearRewardId, battle.ClearRewardId];
        foreach (int id in rewardIds.Where(id => id > 0).Distinct())
        {
            if (data.GetRewardTableEntry(id) is { } configuredReward)
                reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, configuredReward));
        }

        if (!alreadyCleared)
        {
            state.ClearedStages.Add(stage.Id);
            state.LastStage = stage.Id;
            state.Diff = difficulty.Id;
        }

        var response = new ResFastClearArchiveStage { Reward = reward };
        if (receiptKey != null)
        {
            if (state.FastClearReceiptDay != day)
            {
                state.FastClearReceiptDay = day;
                state.FastClearReceipts.Clear();
            }
            state.FastClearReceipts[receiptKey] = Convert.ToBase64String(response.ToByteArray());
        }
        JsonDb.Save();
        return response;
    }
}
