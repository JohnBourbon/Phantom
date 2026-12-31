using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Shop;
using Phantom.Server.Utils;
using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Minigame.TTS;

[GameRequest("/MiniGame/TTS/Enter")]
public class TTSEnter : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterMiniGameTtsTitle req = await ReadData<ReqEnterMiniGameTtsTitle>();
        User user = GetUser();
        ResEnterMiniGameTtsTitle response;
        lock (user)
            response = BuildResponse(req, user);

        await WriteDataAsync(response);
    }

    private ResEnterMiniGameTtsTitle BuildResponse(ReqEnterMiniGameTtsTitle req, User user)
    {
        ResEnterMiniGameTtsTitle response = new();

        List<EventTTSSongGroupManagerRecord_Raw>? songlist = GameData.Instance.EventTTSSongGroupManagerTable.Values
            .Where(x => x.BasicMusicGroup == true).ToList();

        EventTTSManagerRecord_Raw? tutorial = GameData.Instance.EventTTSManagerTable.Values
            .Where(t => t.Id == req.EventTtsManagerTableId).FirstOrDefault();

        if (!user.TTSGameData.TryGetValue(req.EventTtsManagerTableId, out var ttsData))
        {
            ttsData = new TtsDatas();
            ttsData.PurchasedAlbumIds.AddRange([1001, 1002]);
            IntMission(ref ttsData);
            user.TTSGameData[req.EventTtsManagerTableId] = ttsData;
        }

        int[] newSongIds = GameData.Instance.EventTTSSongManagerTable.Values
            .Select(song => song.Id)
            .Except(ttsData.UnlockSongId)
            .ToArray();
        if (newSongIds.Length > 0)
        {
            ttsData.UnlockSongId.AddRange(newSongIds);
            ttsData.PurchasedAlbumIds.AddRangeUnique([1001, 1002]);
        }

        response.HasFinishedTutorial = ttsData.IsFinishTutorial;
        response.LastPlayedDifficulty = ttsData.LastDifficulty;
        var missionList = MiniGameHelper.ToProtoDict<int, NetMiniGameTtsMissionData, MiniGameTtsMissionData>(ttsData.MissionData);
        response.MissionDataList.AddRange(missionList.Values);
        //response.NewBadgeEventTtsSongManagerTableIds.AddRange(ttsData.BadgeSongId);
        response.NewUnlockedEventTtsSongManagerTableIds.AddRange(newSongIds);
        response.PlayCount = ttsData.AllPlayCount;
        var unlockedSongs = ttsData.UnlockSongId.ToHashSet();
        var songsByGroup = GameData.Instance.EventTTSSongManagerTable.Values.ToLookup(song => song.GroupId);
        // Reflect the songs already available on Phantom in the shop UI.
        var availableAlbums = GameData.Instance.TTSAlbumShopTable.Values
            .Where(album => album.IsActive && songsByGroup.Contains(album.SongGroupId) &&
                songsByGroup[album.SongGroupId].All(song => unlockedSongs.Contains(song.Id)))
            .Select(album => album.Id);
        response.PurchasedAlbumIds.AddRange(ttsData.PurchasedAlbumIds.Union(availableAlbums));
        var now = DateTime.UtcNow;
        response.ServerTimeStamp = Timestamp.FromDateTime(now);
        var songPlayList = MiniGameHelper.ToProtoList<NetMiniGameTtsSongPlayData, MiniGameTtsSongPlayData>(ttsData.SongPlayData);
        response.SongPlayDataList.AddRange(songPlayList);
        response.TotalPlayTime = ttsData.TotalPlayTime;
        response.AvailableEventTtsSongManagerTableIds.AddRange(ttsData.UnlockSongId);
        response.AlbumRedDotCutoffDateFromShop = ttsData.DateFromShop;
        response.HasSelectProceedOnExpertAlertPopUp = true;
        var notice = GameData.Instance.EventTTSProductNoticeManagerTable.Values
            .Where(entry => entry.NoticeDate <= now && entry.NoticeDate > now.AddDays(-1))
            .OrderByDescending(entry => entry.NoticeDate)
            .ThenByDescending(entry => entry.Id)
            .FirstOrDefault();
        if (notice != null && ttsData.ShownProductNoticeIds.Add(notice.Id))
        {
            response.NewEventTtsProductNoticeManagerTableId = notice.Id;
        }
        if (ttsData.SkinData.BackgroundSkinObjectId == 0)
        {
            List<EventTTSSkinObjectRecord_Raw>? skin = GameData.Instance.EventTTSSkinObjectTable.Values
                .Where(x => x.IsFree == true).ToList();
            NetUserMiniGameTtsSkinData ttsSkinData = new();
            ttsSkinData.BackgroundSkinObjectId = skin.FirstOrDefault(x => x.SkinObjectType == EventTTSSkinObjectType.BG).Id;
            ttsSkinData.NoteSkinObjectId = skin.FirstOrDefault(x => x.SkinObjectType == EventTTSSkinObjectType.Note).Id;
            var charskin = skin.Where(x => x.SkinObjectType == EventTTSSkinObjectType.Character).ToList();
            if (charskin.Count == 3)
            {
                ttsSkinData.FirstCharacterSkinObjectId = charskin[0].Id;
                ttsSkinData.SecondCharacterSkinObjectId = charskin[1].Id;
                ttsSkinData.ThirdCharacterSkinObjectId = charskin[2].Id;
            }
            ttsData.SkinData = MiniGameHelper.FromProto<UserMiniGameTtsSkinData, NetUserMiniGameTtsSkinData>(ttsSkinData);
            response.UserSkinData = ttsSkinData;
            foreach (var item in skin)
            {
                ttsData.BuySkinObject.Add(item.Id);
            }
        }
        else
        {
            response.UserSkinData = MiniGameHelper.ToProto<NetUserMiniGameTtsSkinData, UserMiniGameTtsSkinData>(ttsData.SkinData);
        }

        if (ttsData.PurchasedAlbumIds.Count > 0)
        {
            response.ExpertUnlockResult = MiniGameTtsExpertUnlockResult.AlreadyUnlocked;
        }
        else
        {
            response.ExpertUnlockResult = MiniGameTtsExpertUnlockResult.NotUnlocked;
        }

        RankData rank = GetRank();

        NetMiniGameTtsTotalRankData? myfrank = rank.TtsRankDatas.TotalGetUserRank((long)user.ID, MiniGameTtsRankingType.Friend);
        if (myfrank != null)
        {
            NetMyMiniGameTtsTotalRankData mfrank = new()
            {
                Position = myfrank.Position,
                Score = myfrank.Score
            };

            response.MyFriendTotalRankData = mfrank;
        }
        else
        {
            response.MyFriendTotalRankData = new()
            {
                Position = 999,
                Score = 0
            };
        }

        NetMiniGameTtsTotalRankData? myurank = rank.TtsRankDatas.TotalGetUserRank((long)user.ID, MiniGameTtsRankingType.Union);
        if (myurank != null)
        {
            NetMyMiniGameTtsTotalRankData murank = new()
            {
                Position = myurank.Position,
                Score = myurank.Score
            };

            response.MyUnionTotalRankData = murank;
        }
        else
        {
            response.MyUnionTotalRankData = new()
            {
                Position = 999,
                Score = 0
            };
        }

        IntMission(ref ttsData);        

        response.UserData = LobbyHandler.CreateWholeUserDataFromDbUser(user);
        response.UserData.GuildName = GuildService.FindMembership(user.ID)?.Guild.Name ?? "";

        JsonDb.Save();

        return response;
    }

    public static void IntMission(ref TtsDatas ttsDatas)
    {
        if (ttsDatas.MissionData.Count > 0)
        {
            var mlist = GameData.Instance.EventTTSMissionTable.Values.ToList();
            if (mlist.Count > ttsDatas.MissionData.Count)
            {
                foreach (var item in mlist)
                {
                    if (!ttsDatas.MissionData.ContainsKey(item.Id))
                    {
                        ttsDatas.MissionData.TryAdd(item.Id, new()
                        {
                            IsReceived = false,
                            MissionId = item.Id,
                            Progress = 0
                        });
                    }
                }
            }
        }
        else
        {
            var mlist = GameData.Instance.EventTTSMissionTable.Values.ToList();
            foreach (var item in mlist)
            {
                ttsDatas.MissionData.TryAdd(item.Id, new()
                {
                    IsReceived = false,
                    MissionId = item.Id,
                    Progress = 0
                });
            }
        }
    }
}
