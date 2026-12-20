using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/simplemode/start")]
public class SimpleModeStart : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqStartSimRoomSimpleMode>();
        var user = GetUser();
        ResStartSimRoomSimpleMode response;
        lock (user)
            response = Start(user);
        await WriteDataAsync(response);
    }

    private static ResStartSimRoomSimpleMode Start(User user)
    {
        user.ResetDataIfNeeded();
        var response = new ResStartSimRoomSimpleMode { Result = SimRoomResult.Reset };
        var room = user.ResetableData.SimRoomData;
        if (room.Entered)
        {
            if (!room.SimpleMode)
                return response;
        }
        else
        {
            if (SimRoomRun.SimpleChapter() is not { } chapter)
                return response;

            var oldEvents = room.Events;
            room.Events = [];
            if (SimRoomHelper.GetSimRoomEvents(user, chapter.DifficultyId, chapter.Chapter).Count == 0)
            {
                room.Events = oldEvents;
                return response;
            }

            room.Entered = true;
            room.SimpleMode = true;
            room.SimpleBuffSelectionPending = false;
            room.CurrentDifficulty = chapter.DifficultyId;
            room.CurrentChapter = chapter.Chapter;
            room.Buffs = [];
            room.RemovedLegacyBuffs.Clear();
            room.RemainingHps = [];
            room.CurrentSeasonData.IsOverclock = false;
            foreach (var roomEvent in room.Events.Where(entry => entry.Battle.Id > 0 && entry.Location.Order == 1))
            {
                roomEvent.Battle.Progress = (int)SimRoomBattleEventProgress.RewardWaiting;
                roomEvent.Battle.RemainingTargetHealth = 0;
                SimRoomHelper.GetBuffOptions(user, SimRoomHelper.MToNet(roomEvent).Location);
            }
            user.AddTrigger(Trigger.SimulationRoomStart, 1);
            JsonDb.Save();
        }

        response.Events.AddRange(room.Events.Select(SimRoomHelper.MToNet));
        response.NextSimpleModeBuffSelectionInfo = SimRoomRun.SimpleSelection(user);
        response.Result = SimRoomResult.Success;
        return response;
    }
}
