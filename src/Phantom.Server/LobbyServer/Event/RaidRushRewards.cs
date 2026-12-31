using Google.Protobuf;
using Phantom.Server.Database;
using Phantom.Server.Protos.RaidRush;

namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/raidrush/raid/confirm/rushpointguide")]
public sealed class RaidRushConfirmGuide : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        var response = new ResConfirmRaidRushRushPointGuide { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId))
        {
            lock (user)
            {
                var state = RaidRushService.GetState(user);
                if (!state.PointGuideConfirmed)
                {
                    state.PointGuideConfirmed = true;
                    JsonDb.Save();
                }
            }
            response.PeriodResult = RaidRushPeriodResult.Success;
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/acquire/achievementmissionreward")]
public sealed class RaidRushClaimCompletion : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        var response = new ResAcquireRaidRushRaidAchievementMissionReward { PeriodResult = RaidRushPeriodResult.Failure };
        if (RaidRushService.AcceptsBattle(request.RaidRushManagerId))
        {
            lock (user)
            {
                var state = RaidRushService.Find(user);
                if (state != null && RaidRushService.ClaimAchievements(user, state) is { } reward)
                    response.Reward = reward.ToByteString();
                response.MissionData = RaidRushService.Mission(state);
            }
            response.PeriodResult = RaidRushPeriodResult.Success;
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/trophy/get/totaldata")]
public sealed class RaidRushMedalGallery : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushTrophyTotalData();
        if (RaidRushNavigation.Accepts(request.RaidRushManagerId))
        {
            lock (user)
                response.TrophyDataList.AddRange(RaidRushService.Trophies(RaidRushService.Find(user)));
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/trophy/get/targetbosslist")]
public sealed class RaidRushMedalBosses : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushSelectionRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushTargetBossList();
        if (RaidRushNavigation.Accepts(request.RaidRushManagerId))
        {
            lock (user)
            {
                var state = RaidRushService.Find(user);
                response.ElementData = RaidRushService.Elements(state)
                    .FirstOrDefault(element => element.ElementId == request.SelectionId);
                response.TargetBossList.AddRange(RaidRushService.Presets
                    .Where(preset => preset.ElementId == request.SelectionId)
                    .Select(preset => new NetRaidRushTargetBossData
                    {
                        PresetId = preset.Id,
                        BestRushPoint = state?.BossResults.GetValueOrDefault(preset.Id)?.Points ?? 0
                    }));
                if (response.TargetBossList.MaxBy(boss => boss.BestRushPoint) is { BestRushPoint: > 0 } best)
                    response.BestPresetId = best.PresetId;
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/trophy/update/confirmedrank")]
public sealed class RaidRushConfirmMedals : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqUpdateRaidRushTrophyConfirmedRank>();
        var user = GetUser();
        if (RaidRushNavigation.Accepts(request.RaidRushManagerId))
        {
            lock (user)
            {
                var state = RaidRushService.Find(user);
                if (state != null)
                {
                    bool changed = false;
                    foreach (var trophy in RaidRushService.Trophies(state))
                    {
                        if (trophy.IsNewInProfile &&
                            request.ConfirmedRankByElementId.TryGetValue(trophy.ElementId, out var rank) &&
                            rank == trophy.Rank)
                        {
                            state.ConfirmedMedalRanks[trophy.ElementId] = rank;
                            changed = true;
                        }
                    }
                    if (changed) JsonDb.Save();
                }
            }
        }
        await WriteDataAsync(new RaidRushEmptyResponse());
    }
}

[GameRequest("/raidrush/trophy/confirm/profile")]
public sealed class RaidRushConfirmProfileMedals : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushNavigationRequest>();
        var user = GetUser();
        if (RaidRushNavigation.Accepts(request.RaidRushManagerId))
        {
            lock (user)
            {
                var state = RaidRushService.Find(user);
                if (state != null)
                {
                    var unseen = RaidRushService.Trophies(state).Where(trophy => trophy.IsNewInProfile).ToArray();
                    foreach (var trophy in unseen)
                        state.ConfirmedMedalRanks[trophy.ElementId] = trophy.Rank;
                    if (unseen.Length > 0) JsonDb.Save();
                }
            }
        }
        await WriteDataAsync(new RaidRushEmptyResponse());
    }
}
