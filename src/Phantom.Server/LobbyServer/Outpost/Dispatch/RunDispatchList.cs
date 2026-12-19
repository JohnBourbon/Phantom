using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/rundispatchlist")]
public class RunDispatchList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqRunDispatchList req = await ReadData<ReqRunDispatchList>();

        ResRunDispatchList response = new();

        User user = GetUser();
        if (user.InfraCoreLvl < 5)
        {
            await WriteDataAsync(response);
            return;
        }

        DateTime startTime = DateTime.UtcNow;

        foreach (var item in req.DispatchData)
        {
            DispatchRecord? dispatch = GameData.Instance.DispatchTable.Values
            .Where(x => x.Id == item.Tid).FirstOrDefault();

            var dispatchData = user.UserDispatchData.dispatchDatas.FirstOrDefault(x => x.Tid == item.Tid);
            if (dispatchData != null)
            {
                bool isNewDispatch = dispatchData.IsRun == 0;
                dispatchData.IsRun = 1;
                dispatchData.StartAt = startTime.Ticks;
                dispatchData.EndAt = startTime.AddMinutes(dispatch.TimeMin).Ticks;
                //dispatchData.EndAt = startTime.AddSeconds(dispatch.TimeMin).Ticks;

                if (isNewDispatch)
                    user.AddTrigger(Trigger.SendDispatch, 1);
            }

            user.SelectableDispatchData.Add(new NetSelectableDispatchData()
            {
                DispatchGroupId = dispatch.DispatchGradeId,
                IsRun = true,
                EndAt = startTime.AddMinutes(dispatch.TimeMin).Ticks,
                //EndAt = startTime.AddSeconds(dispatch.TimeMin).Ticks,
                SelectSlotId = item.SelectSlotId,
                SelectTid = item.Tid,
                StartAt = startTime.Ticks
            });

            response.SuccessTidList.Add(item.Tid);
        }
        JsonDb.Save();
        await WriteDataAsync(response);
    }
}
