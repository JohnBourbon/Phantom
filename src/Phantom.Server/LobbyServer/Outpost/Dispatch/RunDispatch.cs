using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/rundispatch")]
public class RunDispatch : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // Auto-Dispatch is a stage 3 client feature. The lobby reports the Core level.
        // Both manual and automatic assignments use the same request fields.
        ReqRunDispatch req = await ReadData<ReqRunDispatch>();

        ResRunDispatch response = new();

        User user = GetUser();
        DateTime startTime = DateTime.UtcNow;

        DispatchRecord? dispatch = GameData.Instance.DispatchTable.Values
            .Where(x => x.Id == req.Tid).FirstOrDefault();
        
        response.DispatchData = new()
        {
            Tid = req.Tid,
            IsRun = 1,
            StartAt = startTime.Ticks,
            EndAt = startTime.AddMinutes(dispatch.TimeMin).Ticks
        };

        var dispatchData = user.UserDispatchData.dispatchDatas.FirstOrDefault(x => x.Tid == req.Tid);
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
            SelectSlotId = req.SelectSlotId,
            SelectTid = req.Tid,
            StartAt = startTime.Ticks
        });

        JsonDb.Save();
        // TODO
        await WriteDataAsync(response);
    }
}
