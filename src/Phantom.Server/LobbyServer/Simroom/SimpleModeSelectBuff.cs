using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/simplemode/selectbuff")]
public class SimpleModeSelectBuff : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSelectSimRoomSimpleModeBuff>();
        var user = GetUser();
        var response = new ResSelectSimRoomSimpleModeBuff { Result = SimRoomResult.Reset };
        lock (user)
        {
            user.ResetDataIfNeeded();
            var room = user.ResetableData.SimRoomData;
            var selection = SimRoomRun.SimpleSelection(user);
            if (selection is not null && request.BuffToAdd > 0 && selection.BuffOptions.Contains(request.BuffToAdd) &&
                (request.BuffToDelete > 0 ? room.LegacyBuffs.Contains(request.BuffToDelete)
                    : room.LegacyBuffs.Count < SimRoomRun.LegacyBuffLimit))
            {
                if (request.BuffToDelete > 0)
                {
                    room.LegacyBuffs.Remove(request.BuffToDelete);
                    room.Buffs.Remove(request.BuffToDelete);
                }
                if (!room.LegacyBuffs.Contains(request.BuffToAdd))
                    room.LegacyBuffs.Add(request.BuffToAdd);
                var next = SimRoomRun.SimpleSelection(user)!;
                response.NextSimpleModeBuffSelectionInfo = next;
                room.SimpleBuffSelectionPending = next.BuffOptions.Count > 0;
                room.Entered = room.SimpleBuffSelectionPending;
                response.Result = room.SimpleBuffSelectionPending ? SimRoomResult.Success : SimRoomResult.Reset;
                JsonDb.Save();
            }
        }

        await WriteDataAsync(response);
    }
}
