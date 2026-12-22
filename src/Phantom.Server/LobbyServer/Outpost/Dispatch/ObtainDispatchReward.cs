using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Pass;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost.Dispatch;

[GameRequest("/outpost/obtaindispatchreward")]
public class ObtainDispatchReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainDispatchReward req = await ReadData<ReqObtainDispatchReward>();

        ResObtainDispatchReward response = new();
        User user = GetUser();
        NetRewardData rewardData = new();
        List<NetUserDispatchData> dispatchDatas = user.UserDispatchData.dispatchDatas;

        // Single claims share this route with Claim All, which unlocks at Core stage 1.
        var requestedIds = req.TidList.Distinct().ToArray();
        if (requestedIds.Length > 1 && user.InfraCoreLvl < 1)
            requestedIds = [];

        foreach (var item in requestedIds)
        {
            DispatchRecord? dispatch = GameData.Instance.DispatchTable.Values.Where(c => c.Id == item).FirstOrDefault();
            int rewardid = dispatch.RewardId;
            PassHelper.RewardsForUser(user, ref rewardData, rewardid);
            user.AddUnique(user.DispatchClearList, item);
            user.UserDispatchData.dispatchDatas.RemoveAll(x => x.Tid == item);
            dispatchDatas.RemoveAll(x => x.Tid == item);

            user.AddTrigger(Trigger.SendDispatchGrade, 1, dispatch.DispatchGradeId);
        }


        List<NetSelectableDispatchData> dispatchtable = user.SelectableDispatchData.Where(x => user.DispatchClearList.Contains(x.SelectTid)).ToList();

        response.Reward = rewardData;
        response.DispatchList.AddRange(dispatchDatas);
        response.SelectableDispatchList.AddRange(dispatchtable);

        JsonDb.Save();
        await WriteDataAsync(response);
    }

}
