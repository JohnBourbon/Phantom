namespace Phantom.Server.LobbyServer.Event.Minigame.AZX;

[GameRequest("/event/minigame/azx/get/reddot/data")]
public class GetAzxRedDotData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // ReqGetMiniGameAzxRedDotData Fields
        //  int AzxId
        ReqGetMiniGameAzxRedDotData req = await ReadData<ReqGetMiniGameAzxRedDotData>();
        User user = GetUser();

        // ResGetMiniGameAzxRedDotData Fields
        //  bool IsDailyMissionAvailable
        //  bool AchievementMissionRewardExists
        ResGetMiniGameAzxRedDotData response = new()
        {
            IsDailyMissionAvailable = !AzxHelper.GetAzxInfo(user, req.AzxId).ScoreDatas.Any(x => x.DateDay == user.GetDateDay() && x.IsDailyRewarded),
            AchievementMissionRewardExists = false
        };


        var data = new ResGetMiniGameAzxData();
        lock (user) { AzxHelper.GetAzxData(user, req.AzxId, ref data); }
        response.AchievementMissionRewardExists = data.AchievementMissionDataList.Any(x =>
            !x.IsReceived && Phantom.Server.Data.GameData.Instance.EventAZXAppleGameMissionTable.TryGetValue(x.MissionId, out var mission) &&
            x.Progress >= mission.MissionConditionValue);
        await WriteDataAsync(response);
    }
}
