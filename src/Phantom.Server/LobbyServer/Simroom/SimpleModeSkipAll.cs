using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/simplemode/skipall")]
public class SimpleModeSkipAll : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqSkipAllSimRoomSimpleMode>();
        var user = GetUser();
        var response = new ResSkipAllSimRoomSimpleMode { Result = SimRoomResult.Reset };
        lock (user)
        {
            user.ResetDataIfNeeded();
            var room = user.ResetableData.SimRoomData;
            if ((!room.Entered || room.SimpleMode) && SimRoomRun.SimpleChapter() is { } chapter)
            {
                bool alreadyReceived = room.ReceivedRewardChapters.Any(entry => entry.Difficulty == chapter.DifficultyId &&
                    entry.Chapter == chapter.Chapter);
                room.CurrentDifficulty = chapter.DifficultyId;
                room.CurrentChapter = chapter.Chapter;
                room.CurrentSeasonData.IsOverclock = false;
                response.Reward = SimRoomHelper.SimRoomReceivedReward(user, chapter.DifficultyId, chapter.Chapter);
                room.Entered = false;
                room.SimpleMode = false;
                room.SimpleBuffSelectionPending = false;
                if (!alreadyReceived)
                    user.AddTrigger(Trigger.SimulationRoomClearWithoutCondition, 1);
                JsonDb.Save();
                response.Result = SimRoomResult.Success;
            }
        }
        await WriteDataAsync(response);
    }
}
