using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/selectbuff")]
public class SelectBuff : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSelectSimRoomBuff>();
        var user = GetUser();
        ResSelectSimRoomBuff response;
        lock (user)
            response = Apply(user, request, ctx!.RequestServices.GetRequiredService<IConfiguration>());
        await WriteDataAsync(response);
    }

    private static ResSelectSimRoomBuff Apply(User user, ReqSelectSimRoomBuff request, IConfiguration configuration)
    {
        user.ResetDataIfNeeded();
        var response = new ResSelectSimRoomBuff { Result = SimRoomResult.Reset };
        var room = user.ResetableData.SimRoomData;
        if (SimRoomRun.FindEvent(user, request.Location, request.Event) is not { } roomEvent)
            return response;

        var battle = roomEvent.Battle;
        if (battle.Id > 0 && SimRoomRun.IsComplete(roomEvent))
        {
            response.Result = SimRoomResult.Success;
            return response;
        }

        // An option can award a buff before its remaining effects are processed.
        var selectionReward = battle.Id == 0 && request.BuffToAdd > 0
            ? roomEvent.Selection.Group.FirstOrDefault(effect => effect.IsDone &&
                effect.SelectionNumber == roomEvent.Selection.SelectedNumber &&
                effect.RandomBuff == request.BuffToAdd)
            : null;
        if ((battle.Id > 0 && (battle.Progress != (int)SimRoomBattleEventProgress.RewardWaiting ||
                !SimRoomRun.CanStart(user, roomEvent) ||
                (request.BuffToAdd > 0 && !battle.BuffOptions.Contains(request.BuffToAdd)))) ||
            (battle.Id == 0 && selectionReward is null) ||
            (request.BuffToDelete > 0 && !room.Buffs.Contains(request.BuffToDelete)))
            return response;

        if (selectionReward is not null)
        {
            if (selectionReward.BuffClaimed)
            {
                response.Result = SimRoomResult.Success;
                return response;
            }
            selectionReward.BuffClaimed = true;
        }

        if (request.BuffToDelete > 0 && request.BuffToDelete != request.BuffToAdd)
            room.Buffs.Remove(request.BuffToDelete);
        if (request.BuffToAdd > 0 && !room.Buffs.Contains(request.BuffToAdd) && !room.LegacyBuffs.Contains(request.BuffToAdd))
            room.Buffs.Add(request.BuffToAdd);

        if (battle.Id > 0)
        {
            battle.Progress = (int)SimRoomBattleEventProgress.RewardReceived;
            if (GameData.Instance.SimulationRoomBattleEventTable.TryGetValue(battle.Id, out var config) &&
                config.EventType == SimulationRoomEvent.BossBattle &&
                roomEvent.Location.Stage == room.Events.Max(entry => entry.Location.Stage))
            {
                response.Reward = SimRoomHelper.SimRoomReceivedReward(user, room.CurrentDifficulty, room.CurrentChapter);
                if (room.CurrentSeasonData.IsOverclock)
                {
                    var now = DateTimeOffset.UtcNow;
                    var calendar = SimRoomCalendar.GetActive(configuration, now);
                    if (calendar.IsSeasonOpen && calendar.Season == room.CurrentSeasonData.CurrentSeason)
                    {
                        var periodStart = SimRoomCalendar.GetRewardPeriodStart(now);
                        var rewards = SimRoomHelper.SimRoomOverclockReceivedReward(user, periodStart);
                        response.RewardByOverclock = rewards.Base;
                        response.RewardByOverclockBoost = rewards.Boost;
                        SimRoomHelper.UpdateOverclockHighScoreData(user, request.Location, calendar.SubSeason, periodStart, now);
                    }
                }
                user.AddTrigger(Trigger.SimulationRoomClearWithoutCondition, 1);
                if (room.SimpleMode)
                    room.SimpleBuffSelectionPending = true;
            }
        }

        JsonDb.Save();
        response.Result = SimRoomResult.Success;
        return response;
    }
}
