using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Liberate;

[GameRequest("/liberate/resetmission")]
public class ResetMission : LobbyMessage
{
    private const int GemPrice = 50;

    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqResetLiberateMission>();
        var user = GetUser();
        ResResetLiberateMission response;
        lock (user)
            response = Reset(user, req.MissionId);

        await WriteDataAsync(response);
    }

    private static ResResetLiberateMission Reset(User user, long slot)
    {
        ResResetLiberateMission response = new() { Error = LiberateDataExpiredError.Expired };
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
        var data = GameData.Instance;
        var mission = progress.MissionData.FirstOrDefault(x => x.Id == slot);
        if (progress.IsCompleted || mission is null || mission.MissionState == LiberateMissionState.Closed ||
            !data.LiberateCharacterTable.TryGetValue(progress.CharacterId, out var character))
            return response;

        long day = LiberateHelper.DailyStart(now).Ticks;
        if (user.LiberateRerollDay != day)
        {
            user.LiberateRerollDay = day;
            user.LiberateRerolledSlots.Clear();
        }

        string key = $"{character.Id}:{slot}";
        if (user.LiberateRerolledSlots.Contains(key) ||
            (character.MissionMaxClearAmount > 0 && progress.RewardedCount >= character.MissionMaxClearAmount))
            return response;

        var step = LiberateHelper.Steps(character).FirstOrDefault(x => x.MissionStep == progress.Step);
        if (step is null)
            return response;

        int group = step.ResetMissionGroupId > 0 ? step.ResetMissionGroupId : step.DefaultMissionGroupId;
        var used = progress.MissionData.Select(x => x.MissionTid).ToHashSet();
        var candidates = data.LiberateMissionTable.Values
            .Where(x => x.GroupId == group && !used.Contains(x.Id)).ToArray();
        long free = Math.Clamp(user.Currency.GetValueOrDefault(CurrencyType.FreeCash), 0, GemPrice);
        long paid = GemPrice - free;
        if (candidates.Length == 0 || !user.CanSubtractCurrency(CurrencyType.ChargeCash, paid))
            return response;

        int index = progress.MissionData.IndexOf(mission);
        var replacement = LiberateHelper.CreateMission(character, slot,
            candidates[Random.Shared.Next(candidates.Length)].Id, now);
        if (free > 0)
            user.SubtractCurrency(CurrencyType.FreeCash, free);
        if (paid > 0)
            user.SubtractCurrency(CurrencyType.ChargeCash, paid);

        user.LiberateRerolledSlots.Add(key);
        progress.MissionData[index] = replacement;
        LiberateHelper.CompleteSocialPointMissions(progress);
        JsonDb.Save();

        response.Data = progress.Clone();
        response.Error = LiberateDataExpiredError.Success;
        foreach (var currency in new[] { CurrencyType.FreeCash, CurrencyType.ChargeCash })
            response.CurrencyList.Add(new NetUserCurrencyData { Type = (int)currency, Value = user.GetCurrencyVal(currency) });
        return response;
    }
}
