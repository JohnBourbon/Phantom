using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/selectdifficulty")]
public class SelectDifficulty : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSelectSimRoomDifficulty>();
        var user = GetUser();
        var calendar = SimRoomCalendar.GetActive(ctx!.RequestServices.GetRequiredService<IConfiguration>(), DateTimeOffset.UtcNow);
        ResSelectSimRoomDifficulty response;
        lock (user)
            response = Start(user, request, calendar);
        await WriteDataAsync(response);
    }

    private static ResSelectSimRoomDifficulty Start(User user, ReqSelectSimRoomDifficulty request,
        NetSimRoomOverclockSeasonData calendar)
    {
        user.ResetDataIfNeeded();
        var response = new ResSelectSimRoomDifficulty { Result = SimRoomResult.Reset };
        var data = GameData.Instance;
        var chapter = data.SimulationRoomChapterTable.Values.FirstOrDefault(entry =>
            entry.Chapter == request.StartingChapter && entry.DifficultyId == request.Difficulty);
        bool overclock = request.OverclockSeason > 0 || request.OverclockSubSeason > 0 || request.OverclockOptionList.Count > 0;
        if (chapter is null || (overclock && (!chapter.OverclockActive || !calendar.IsSeasonOpen ||
            calendar.Season != request.OverclockSeason || calendar.SubSeason != request.OverclockSubSeason ||
            !SimRoomCalendar.OptionsMatch(calendar.Season, request.OverclockOptionList))))
            return response;

        var room = user.ResetableData.SimRoomData;
        var season = room.CurrentSeasonData;
        if (room.Entered && !room.SimpleMode && room.CurrentDifficulty == request.Difficulty &&
            room.CurrentChapter == request.StartingChapter && season.IsOverclock == overclock &&
            (!overclock || (season.CurrentSeason == calendar.Season && season.CurrentSubSeason == calendar.SubSeason &&
                season.CurrentOptionList.SequenceEqual(request.OverclockOptionList))) && room.Events.Count > 0)
        {
            response.Events.AddRange(room.Events.Select(SimRoomHelper.MToNet));
            response.Result = SimRoomResult.Success;
            return response;
        }

        bool continuing = room.Entered && !room.SimpleMode && !season.IsOverclock && !overclock &&
            room.CurrentDifficulty == chapter.DifficultyId && chapter.Chapter == room.CurrentChapter + 1 &&
            room.Events.Any(entry => entry.Battle.Id > 0 && SimRoomRun.IsComplete(entry) &&
                data.SimulationRoomBattleEventTable.GetValueOrDefault(entry.Battle.Id)?.EventType == SimulationRoomEvent.BossBattle);
        var oldEvents = room.Events;
        room.Events = [];
        var events = SimRoomHelper.GetSimRoomEvents(user, request.Difficulty, request.StartingChapter,
            [.. request.OverclockOptionList], request.OverclockSeason, request.OverclockSubSeason);
        if (events.Count == 0)
        {
            room.Events = oldEvents;
            return response;
        }

        room.Entered = true;
        room.SimpleMode = false;
        room.SimpleBuffSelectionPending = false;
        room.CurrentDifficulty = request.Difficulty;
        room.CurrentChapter = request.StartingChapter;
        if (!continuing)
        {
            room.Buffs = [];
            room.RemovedLegacyBuffs.Clear();
            room.RemainingHps = [];
        }
        season.IsOverclock = overclock;
        season.CurrentOptionList = [.. request.OverclockOptionList];
        if (overclock)
        {
            if (season.CurrentSeasonHighScore.Season != calendar.Season)
            {
                var previousScore = season.CurrentSeasonHighScore;
                if (previousScore.Season > 0 && previousScore.OptionLevel > 0)
                    season.PreviousSeasonHighScores[previousScore.Season] = previousScore;

                season.CurrentSeasonHighScore = season.PreviousSeasonHighScores.GetValueOrDefault(calendar.Season)
                    ?? new OverclockHighScoreData();
            }
            if (season.CurrentSubSeasonHighScore.Season != calendar.Season ||
                season.CurrentSubSeasonHighScore.SubSeason != calendar.SubSeason)
                season.CurrentSubSeasonHighScore = new OverclockHighScoreData();
            season.CurrentSeason = calendar.Season;
            season.CurrentSubSeason = calendar.SubSeason;
        }
        user.AddTrigger(Trigger.SimulationRoomStart, 1);
        JsonDb.Save();
        response.Events.AddRange(events);
        response.Result = SimRoomResult.Success;
        return response;
    }
}
