using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Services;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/User/Get")]
public class GetUser : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetUserData req = await ReadData<ReqGetUserData>();
        ResGetUserData response = new();
        User user = GetUser();
        user.ResetDataIfNeeded();

        var battleTime = NetUtils.GetOutpostBattleTime(DateTime.UtcNow - user.BattleTime);


        response.User = LobbyHandler.CreateNetUserDataFromUser(user);
        response.Gsn = GuildService.FindMembership(user.ID)?.Number ?? 0;
        response.ResetHour = JsonDb.Instance.ResetHourUtcTime;
        response.OutpostBattleTime = battleTime;
        response.IsSimple = req.IsSimple;

        // A user refresh replaces the client's Outpost level and cached case rates together.
        lock (user)
        {
            response.OutpostBattleLevel = user.OutpostBattleLevel.Clone();
            response.TimeRewardBuffs.AddRange(NetUtils.GetOutpostTimeReward(user));
        }

        foreach (KeyValuePair<CurrencyType, long> item in user.Currency)
        {
            response.Currency.Add(new NetUserCurrencyData() { Type = (int)item.Key, Value = item.Value });
        }
        response.RepresentationTeam = NetUtils.GetDisplayedTeam(user);

        response.LastClearedNormalMainStageId = user.LastNormalStageCleared;
        response.LastClearedStoryStageId = user.LastStoryStageCleared;
        response.LastClearedHardMainStageId = user.LastHardStageCleared;
        response.LastClearedMod = user.LastClearedDifficulty;

        // Restore completed tutorials. GroupID is the first 4 digits of the Table ID.
        foreach (KeyValuePair<int, ClearedTutorialData> item in user.ClearedTutorialDataNew)
        {
            response.User.Tutorials.Add(new NetTutorialData()
            {
                GroupId = item.Key,
                LastClearedTid = item.Value.Id,
                LastClearedVersion = item.Value.VersionGroup
            });
        }

        response.CommanderRoomJukeboxBgm = new NetJukeboxBgm() { JukeboxTableId = user.CommanderMusic.TableId, Type = NetJukeboxBgmType.JukeboxTableId, Location = NetJukeboxLocation.CommanderRoom };
        response.LobbyJukeboxBgm = new NetJukeboxBgm() { JukeboxTableId = user.LobbyMusic.TableId, Type = NetJukeboxBgmType.JukeboxTableId, Location = NetJukeboxLocation.Lobby };

        await WriteDataAsync(response);
    }
}
