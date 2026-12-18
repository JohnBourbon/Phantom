using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Liberate;

[GameRequest("/liberate/completemission")]
public class CompleteMission : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqCompleteLiberateMission>();
        var user = GetUser();
        ResCompleteLiberateMission response;
        lock (user)
            response = Complete(user, req.MissionId);

        await WriteDataAsync(response);
    }

    private ResCompleteLiberateMission Complete(User user, long slot)
    {
        ResCompleteLiberateMission response = new() { Error = LiberateDataExpiredError.Expired };
        if (!user.LiberateDatas.TryGetValue(user.CurCharacterIdId, out var progress))
            return response;

        var now = DateTime.UtcNow;
        if (LiberateHelper.Refresh(progress, now))
        {
            JsonDb.Save();
            response.Data = progress.Clone();
            return response;
        }

        response.Data = progress.Clone();
        var mission = progress.MissionData.FirstOrDefault(x => x.Id == slot);
        if (mission?.MissionState == LiberateMissionState.Rewarded)
        {
            response.Error = LiberateDataExpiredError.Success;
            return response;
        }

        if (progress.IsCompleted || mission is null || mission.MissionState != LiberateMissionState.Running ||
            !GameData.Instance.LiberateCharacterTable.TryGetValue(progress.CharacterId, out var character) ||
            (character.MissionMaxClearAmount > 0 && progress.RewardedCount >= character.MissionMaxClearAmount) ||
            !GameData.Instance.LiberateMissionTable.TryGetValue(mission.MissionTid, out var definition) ||
            !LiberateHelper.HasMissionProgress(GameContext, user, mission, definition, now))
            return response;

        mission.MissionState = LiberateMissionState.Rewarded;
        progress.ProgressPoint += definition.MissionPointValue;
        progress.RewardedCount++;
        JsonDb.Save();

        response.Data = progress.Clone();
        response.Error = LiberateDataExpiredError.Success;
        return response;
    }
}
