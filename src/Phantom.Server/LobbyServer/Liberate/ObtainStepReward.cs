using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Liberate;

[GameRequest("/liberate/obtainstepreward")]
public class ObtainStepReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqObtainLiberateStepReward>();
        var user = GetUser();
        ResObtainLiberateStepReward response;
        lock (user)
            response = Obtain(user);

        await WriteDataAsync(response);
    }

    private static ResObtainLiberateStepReward Obtain(User user)
    {
        ResObtainLiberateStepReward response = new() { Error = LiberateDataExpiredError.Expired };
        if (!user.LiberateDatas.TryGetValue(user.CurCharacterIdId, out var progress))
            return response;

        response.Data = progress.Clone();
        var data = GameData.Instance;
        if (progress.IsCompleted || !data.LiberateCharacterTable.TryGetValue(progress.CharacterId, out var character))
            return response;

        var steps = LiberateHelper.Steps(character);
        int index = Array.FindIndex(steps, x => x.MissionStep == progress.Step);
        if (index < 0 || progress.ProgressPoint < steps[index].StepUpExp ||
            data.GetRewardTableEntry(steps[index].RewardId) is not { } reward)
            return response;

        var updated = progress.Clone();
        updated.ProgressPoint -= steps[index].StepUpExp;
        if (index + 1 == steps.Length)
        {
            updated.IsCompleted = true;
        }
        else
        {
            var next = steps[index + 1];
            var now = DateTime.UtcNow;
            LiberateHelper.Refresh(updated, now);
            if (next.DefaultMissionGroupId != steps[index].DefaultMissionGroupId &&
                !LiberateHelper.SetMissions(updated, character, next, now, keepRewarded: true))
                return response;
            updated.Step = next.MissionStep;
            LiberateHelper.CompleteSocialPointMissions(updated);
        }

        response.Reward = RewardUtils.RegisterRewardsForUser(user, reward);
        user.LiberateDatas[updated.CharacterId] = updated;
        JsonDb.Save();

        response.Data = updated.Clone();
        response.Error = LiberateDataExpiredError.Success;
        return response;
    }
}
