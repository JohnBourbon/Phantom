using Phantom.Server.Data;
using Phantom.Server.Utils;
namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/getoutpostdata")]
public class GetOutpostData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetOutpostData req = await ReadData<ReqGetOutpostData>();
        User user = GetUser();
        user.ResetDataIfNeeded();

        // Enter reset: restore stamina on each outpost entry (private server convenience)
        var infracore = GameData.Instance.GetInfracoreGrade(user.InfraCoreLvl);
        if (infracore != null)
        {
            int staminaVal = 2 + (infracore.FunctionList.Count > 4 ? infracore.FunctionList[4].Function : 0);
            user.Currency[CurrencyType.ContentStamina] = staminaVal;
        }

        var battleTime = NetUtils.GetOutpostBattleTime(DateTime.UtcNow - user.BattleTime);

        ResGetOutpostData response = new()
        {
            OutpostBattleLevel = user.OutpostBattleLevel,
            Jukeboxv2 = new NetUserJukeboxDataV2() { CommandBgm = new() { Type = NetJukeboxBgmType.JukeboxTableId, JukeboxTableId = user.CommanderMusic.TableId } }
        };

        // TODO: do not hard code this!
        //response.Jukebox.List.AddRange([5, 9999901, 4001, 4002, 4003, 4004, 4005, 4006, 12, 4007, 4008, 4009, 4010, 4011, 4012, 4013, 4014, 4015, 4016, 4017, 4018, 4019, 4020, 4021, 4022, 4023, 4024, 4025, 4026, 4027, 4028, 4029, 4030, 4031, 4032, 4033, 4034, 4036, 5001, 5002, 5003, 5004, 5005, 5006, 5007, 5008, 5009, 5010, 5011, 5012]);
        //response.JukeboxV2.JukeboxTableIds.AddRange([5, 9999901, 4001, 4002, 4003, 4004, 4005, 4006, 12, 4007, 4008, 4009, 4010, 4011, 4012, 4013, 4014, 4015, 4016, 4017, 4018, 4019, 4020, 4021, 4022, 4023, 4024, 4025, 4026, 4027, 4028, 4029, 4030, 4031, 4032, 4033, 4034, 4036, 5001, 5002, 5003, 5004, 5005, 5006, 5007, 5008, 5009, 5010, 5011, 5012]);


        // Send default songs plus songs the user has unlocked
        response.Jukeboxv2.JukeboxTableIds.AddRange(JukeboxUtils.GetUnlockedSongs(user));

        response.OutpostBattleLevel = user.OutpostBattleLevel;
        response.OutpostBattleTime = battleTime;

        response.Data.AddRange(OutpostLayout.GetSnapshot(user));

        response.TimeRewardBuffs.AddRange(NetUtils.GetOutpostTimeReward(user));
        response.ConditionTriggerTidList.AddRange(user.ClearedOutpostScenarioIds);

        // TODO
        await WriteDataAsync(response);
    }
}