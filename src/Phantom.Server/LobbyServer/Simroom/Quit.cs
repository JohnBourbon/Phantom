using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/quit")]
public class Quit : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqQuitSimRoom>();
        var user = GetUser();
        lock (user)
        {
            user.ResetDataIfNeeded();
            var room = user.ResetableData.SimRoomData;
            if (room.Entered)
            {
                room.LegacyBuffs.RemoveAll(buff => request.BuffsToDelete.Contains(buff));
                room.LegacyBuffs.AddRange(request.BuffsToAdd.Intersect(room.Buffs).Except(room.LegacyBuffs)
                    .Take(Math.Max(0, SimRoomRun.LegacyBuffLimit - room.LegacyBuffs.Count)));
            }
            room.Entered = false;
            room.SimpleMode = false;
            room.SimpleBuffSelectionPending = false;
            room.Events = [];
            room.RemainingHps = [];
            room.Buffs = [];
            room.RemovedLegacyBuffs.Clear();
            room.CurrentSeasonData.IsOverclock = false;
            JsonDb.Save();
        }
        await WriteDataAsync(new ResQuitSimRoom { Result = SimRoomResult.Success });
    }
}
