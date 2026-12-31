using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Data;
using Phantom.Server.LobbyServer.Guild;
using Phantom.Server.LobbyServer.Event;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/User/GetProfile")]
public class GetUserProfile : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetProfileData req = await ReadData<ReqGetProfileData>();
        User? user = GetUser((ulong)req.TargetUsn);
        ResGetProfileData response = new();

        if (user != null)
        {
            response.Data = new NetProfileData
            {
                User = LobbyHandler.CreateWholeUserDataFromDbUser(user),
                LastActionAt = user.LastLogin.Ticks,
                Exp = user.userPointData.ExperiencePoint,
            };
            if (GuildService.FindMembership(user.ID) is { } guild)
            {
                response.Data.Guild = GuildResponse.CreateSummary(guild);
                response.Data.User.GuildName = guild.Guild.Name;
            }
            var characterTable = GameData.Instance.CharacterTable;
            var characterCounts = user.Characters.Select(character => character.Tid).Distinct()
                .GroupBy(id => characterTable.TryGetValue(id, out var character)
                    ? character.Corporation
                    : CorporationType.None);
            foreach (var count in characterCounts)
            {
                response.Data.CharacterCount.Add(new NetCharacterCount
                {
                    CorporationType = (int)count.Key,
                    Count = count.Count()
                });
            }

            lock (user)
            {
                var medals = RaidRushService.ProfileMedals(RaidRushService.Find(user));
                // Preserve the 155 trophy field through the legacy NetProfileData schema.
                response.Data.MergeFrom(medals.ToByteString());
                response.Data.LastTribeTowerFloor = user.TowerProgress.GetValueOrDefault(CorporationTowerType.ALL);

                var overclock = user.ResetableData.SimRoomData.CurrentSeasonData;
                var currentScore = overclock.CurrentSeasonHighScore;
                var overclockScores = overclock.PreviousSeasonHighScores.Values
                    .Where(score => score.Season != currentScore.Season)
                    .Append(currentScore)
                    .Where(score => score.Season > 0 && score.OptionLevel > 0)
                    .OrderByDescending(score => score.Season);
                foreach (var score in overclockScores)
                {
                    response.Data.SimRoomOverclockHighScoreLevel =
                        Math.Max(response.Data.SimRoomOverclockHighScoreLevel, score.OptionLevel);
                    response.Data.SimRoomOverclockHighScoreData.Add(new NetProfileSimRoomOverclockHighScoreData
                    {
                        Season = score.Season,
                        OptionLevel = score.OptionLevel,
                        OptionList = { score.OptionList }
                    });
                }

                var ownedFrames = user.GetOwnedProfileFrameIds().ToArray();
                foreach (var frameId in ownedFrames.Reverse())
                {
                    response.Data.ProfileFrames.Add(new NetProfileFrameData
                    {
                        FrameTid = frameId,
                        AcquiredAt = Timestamp.FromDateTimeOffset(
                            user.ProfileFrameAcquiredAt.GetValueOrDefault(frameId, DateTimeOffset.UnixEpoch))
                    });
                }

                response.Data.ProfileFrameHistoryType = user.ProfileFrameHistoryType;
                foreach (var (slot, frameId) in user.RepresentativeProfileFrames.OrderBy(frame => frame.Key))
                {
                    if (ownedFrames.Contains(frameId))
                        response.Data.RepresentativeProfileFrames.Add(new NetProfileRepresentativeFrame
                        {
                            Slot = slot,
                            FrameTableId = frameId
                        });
                }
                response.Data.RecentAcquireFilterTypes.AddRange(user.RecentAcquireFrameFilterTypes);

                // The profile groups these campaign series into Memoirs, Call Logs and Data.
                var gameData = GameData.Instance;
                var ownedMemories = user.Memorial.ToHashSet();
                var memorialCounts = gameData.MemorialMemoryTable.Values
                    .Where(memory => !memory.IsHidden && ownedMemories.Contains(memory.MemorialMemoryId) &&
                        gameData.MemorialSeriesTable.TryGetValue(memory.MemorialMemorySeriesId, out var series) &&
                        !series.IsEventMemorial)
                    .GroupBy(memory => memory.MemorialMemorySeriesId);
                foreach (var count in memorialCounts)
                {
                    response.Data.MemorialCount.Add(new NetMemorialCount
                    {
                        MemorialSeriesId = count.Key,
                        Count = count.Count()
                    });
                }
                response.Data.JukeboxCount = user.JukeboxBgm?.Count ?? 0;
            }
            response.Data.CostumeCount = user.CostumeList.Count;
            response.Data.InfraCoreLv = user.InfraCoreLvl;
            response.Data.LastCampaignNormalStageId = user.LastNormalStageCleared;
            response.Data.LastCampaignHardStageId = user.LastHardStageCleared;
            response.Data.OutpostOpenState = user.MainQuestData.ContainsKey(25);
            response.Data.Desc = GameContext.Users.Where(u => u.ID == user.ID)
                .Select(u => u.Description).FirstOrDefault() ?? string.Empty;
            var highestCharacterLevel = user.Characters.Select(character => character.Level).DefaultIfEmpty().Max();
            response.Data.SynchroLv = highestCharacterLevel < 200 ? highestCharacterLevel : user.SynchroDeviceLevel;
            response.Data.SynchroSlotCount = user.SynchroSlots.Count(x => x.CharacterSerialNumber != 0);
            for (int i = 0; i < user.RepresentationTeamDataNew.Length; i++)
            {
                long csn = user.RepresentationTeamDataNew[i];
                CharacterModel? c = user.GetCharacterBySerialNumber(csn);

                if (c != null)
                {
                    response.Data.ProfileTeam.Add(new NetProfileTeamSlot() { Slot = i + 1, Default = new() { CostumeId = c.CostumeId, Csn = c.Csn, Grade = c.Grade, Lv = c.Level, Skill1Lv = c.Skill1Lvl, Skill2Lv = c.Skill2Lvl, Tid = c.Tid, UltiSkillLv = c.UltimateLevel } });
                }
            }
            foreach (var research in user.ResearchProgress)
            {
                response.Data.Recycle.Add(new NetUserRecycleRoomData
                {
                    Tid = research.Key,
                    Lv = research.Value.Level
                });
            }

            if (user.CompletedTacticAcademyLessons.Count > 0)
                response.Data.LastTacticAcademyClass = GameData.Instance.GetTacticAcademyLesson(user.CompletedTacticAcademyLessons.Last()).GroupId;
            if (user.CompletedTacticAcademyLessons.Count > 0)
                response.Data.LastTacticAcademyLesson = user.CompletedTacticAcademyLessons.Last();
        }

        await WriteDataAsync(response);
    }
}
