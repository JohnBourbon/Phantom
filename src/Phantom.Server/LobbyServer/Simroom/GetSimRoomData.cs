using Phantom.Server.Data;
using Phantom.Server.Utils;
using Google.Protobuf.WellKnownTypes;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/get")]
public class GetSimRoomData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetSimRoom>();
        User user = GetUser();
        ResGetSimRoom response;
        lock (user)
        {
            user.ResetDataIfNeeded();
            response = BuildResponse(user);
        }
        await WriteDataAsync(response);
    }

    private ResGetSimRoom BuildResponse(User user)
    {

        // ResGetSimRoom Fields 
        //   SimRoomStatus Status
        //   int CurrentDifficulty
        //   long NextRenewAt
        //   RepeatedField<NetSimRoomChapterInfo> ClearInfos
        //   RepeatedField<NetSimRoomEvent> Events
        //   RepeatedField<NetSimRoomCharacterHp> RemainingHps
        //   RepeatedField<int> Buffs
        //   RepeatedField<int> LegacyBuffs
        //   RepeatedField<int> OverclockOptionList
        //   NetSimRoomOverclockData OverclockData
        //   Timestamp NextLegacyBuffResetDate
        //   NetSimRoomSimpleModeBuffSelectionInfo NextSimpleModeBuffSelectionInfo
        //   NetSimRoomChapterInfo LastPlayedChapter
        //   bool IsSimpleModeSkipEnabled


        var CurrentDifficulty = user.ResetableData.SimRoomData.CurrentDifficulty;
        var currentChapter = user.ResetableData.SimRoomData.CurrentChapter;
        var buffs = user.ResetableData.SimRoomData.Buffs;
        var legacyBuffs = user.ResetableData.SimRoomData.LegacyBuffs;

        ResGetSimRoom response = new()
        {
            Status = SimRoomStatus.Ready,
            CurrentDifficulty = CurrentDifficulty,
            // NextRenewAt: Resets at 2 AM daily
            NextRenewAt = DateTimeHelper.GetNextDayAtTime("China Standard Time", 2).Ticks,
            // NextLegacyBuffResetDate: Resets at 2 AM every Tuesday
            NextLegacyBuffResetDate = DateTimeHelper.GetNextWeekdayAtTime("China Standard Time", DayOfWeek.Tuesday, 2).ToTimestamp(),
            IsSimpleModeSkipEnabled = user.ResetableData.SimRoomData.IsSimpleModeSkipEnabled,
            LastPlayedChapter = new NetSimRoomChapterInfo()
            {
                Chapter = currentChapter,
                Difficulty = CurrentDifficulty,
            }
        };

        // LegacyBuffs
        response.LegacyBuffs.AddRange(legacyBuffs);

        // OverclockData
        try
        {
            response.OverclockData = GetOverclockData(user: user);
        }
        catch (Exception ex)
        {
            Logging.WriteLine($"Get OverclockData Exception: {ex.Message}", LogType.Error);
        }

        // ClearInfos
        response.ClearInfos.AddRange(GetClearInfos(user));

        // OverclockOptionList
        if (user.ResetableData.SimRoomData.CurrentSeasonData.IsOverclock)
        {
            response.OverclockOptionList.AddRange(user.ResetableData.SimRoomData.CurrentSeasonData.CurrentOptionList);
        }

        // check if user is in sim room
        if (user.ResetableData.SimRoomData.Entered)
        {
            response.Status = SimRoomStatus.Progress;
            response.Events.AddRange(user.ResetableData.SimRoomData.Events.Select(SimRoomHelper.MToNet));

            // TODO: Get RemainingHps
            response.RemainingHps.AddRange(GetCharacterHp(user));

            // Buffs = Buffs + LegacyBuffs
            response.Buffs.AddRange(buffs.Union(legacyBuffs));

        }
        response.NextSimpleModeBuffSelectionInfo = SimRoomRun.SimpleSelection(user);
        return response;
    }

    /// <summary>
    /// Get clear infos
    /// </summary>
    /// <param name="user"></param>
    /// <returns>List of cleared chapters</returns>
    private static List<NetSimRoomChapterInfo> GetClearInfos(User user)
    {
        List<NetSimRoomChapterInfo> clearInfos = [];
        try
        {
            var receivedRewards = user.ResetableData.SimRoomData.ReceivedRewardChapters;
            if (receivedRewards.Count > 0)
            {
                // Get the last received reward chapter
                var lastReceivedReward = receivedRewards.OrderBy(x => x.Difficulty).ThenBy(x => x.Chapter).LastOrDefault();
                if (lastReceivedReward is not null)
                {
                    var CurrentDifficulty = lastReceivedReward.Difficulty;
                    var CurrentChapter = lastReceivedReward.Chapter;

                    // Get all chapters where difficulty is less than or equal to current difficulty
                    var ChapterRecords = GameData.Instance.SimulationRoomChapterTable.Values.Where(x => x.DifficultyId <= CurrentDifficulty).ToList();

                    foreach (var chapterRecord in ChapterRecords)
                    {
                        // check if chapter is less than or equal to current chapter
                        if (chapterRecord.DifficultyId == CurrentDifficulty && chapterRecord.Chapter <= CurrentChapter)
                        {
                            clearInfos.Add(new NetSimRoomChapterInfo()
                            {
                                Chapter = chapterRecord.Chapter,
                                Difficulty = chapterRecord.DifficultyId,
                            });
                        }
                        // check if difficulty is less than current difficulty
                        else if (chapterRecord.DifficultyId < CurrentDifficulty)
                        {
                            clearInfos.Add(new NetSimRoomChapterInfo()
                            {
                                Chapter = chapterRecord.Chapter,
                                Difficulty = chapterRecord.DifficultyId,
                            });
                        }
                    }
                }
            }
        }
        catch (Exception e)
        {
            Logging.WriteLine($"Get ClearInfos Exception: {e.Message}", LogType.Error);
        }
        return clearInfos;
    }

    public static List<NetSimRoomCharacterHp> GetCharacterHp(User user)
    {
        List<NetSimRoomCharacterHp> hps = [];
        var userRemainingHps = user.ResetableData.SimRoomData.RemainingHps;
        foreach (var userRemainingHp in userRemainingHps)
        {
            hps.Add(new() { Csn = userRemainingHp.Csn, Hp = userRemainingHp.Hp });
        }
        return hps;
    }

    private NetSimRoomOverclockData GetOverclockData(User user)
    {
        var currentSeasonData = user.ResetableData.SimRoomData.CurrentSeasonData;
        var now = DateTimeOffset.UtcNow;
        var calendar = SimRoomCalendar.GetActive(ctx!.RequestServices.GetRequiredService<IConfiguration>(), now);
        var seasonScore = calendar.IsSeasonOpen && currentSeasonData.CurrentSeasonHighScore.Season == calendar.Season
            ? currentSeasonData.CurrentSeasonHighScore : new OverclockHighScoreData();
        var subSeasonScore = currentSeasonData.CurrentSubSeasonHighScore;
        if (!calendar.IsSeasonOpen || subSeasonScore.Season != calendar.Season || subSeasonScore.SubSeason != calendar.SubSeason ||
            !(subSeasonScore.CreatedAt?.ToDateTimeOffset() >= SimRoomCalendar.GetRewardPeriodStart(now)))
            subSeasonScore = new OverclockHighScoreData();

        var netOverclockData = new NetSimRoomOverclockData
        {
            HasClearedLevel50 = currentSeasonData.HasClearedLevel50,
            WasInfinitePopupChecked = currentSeasonData.WasInfinitePopupChecked,
            WasMainSeasonResetPopupChecked = currentSeasonData.WasMainSeasonResetPopupChecked,
            WasSubSeasonResetPopupChecked = currentSeasonData.WasSubSeasonResetPopupChecked,

            // CurrentSeasonData
            CurrentSeasonData = calendar,

            // CurrentSeasonHighScore
            CurrentSeasonHighScore = new NetSimRoomOverclockHighScoreData
            {
                CreatedAt = seasonScore.CreatedAt ?? Timestamp.FromDateTime(DateTime.UnixEpoch),
                Season = seasonScore.Season,
                SubSeason = seasonScore.SubSeason,
                OptionList = { seasonScore.OptionList },
                OptionLevel = seasonScore.OptionLevel,
            },
            // CurrentSubSeasonHighScore
            CurrentSubSeasonHighScore = new NetSimRoomOverclockHighScoreData
            {
                CreatedAt = subSeasonScore.CreatedAt ?? Timestamp.FromDateTime(DateTime.UnixEpoch),
                Season = subSeasonScore.Season,
                SubSeason = subSeasonScore.SubSeason,
                OptionList = { subSeasonScore.OptionList },
                OptionLevel = subSeasonScore.OptionLevel,
            },

            // LatestOption
            LatestOption = new NetSimRoomOverclockOptionSettingData
            {
                Season = currentSeasonData.LatestOption.Season,
                OptionList = { currentSeasonData.LatestOption.OptionList },
            }
        };
        return netOverclockData;
    }
}
