using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/proceednikkefunction")]
public class ProceedNikkeFunction : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqProceedSimRoomNikkeFunction>();
        var user = GetUser();
        ResProceedSimRoomNikkeFunction response;
        lock (user)
            response = Apply(user, request);
        await WriteDataAsync(response);
    }

    private static ResProceedSimRoomNikkeFunction Apply(User user, ReqProceedSimRoomNikkeFunction request)
    {
        user.ResetDataIfNeeded();
        var response = new ResProceedSimRoomNikkeFunction { Result = SimRoomResult.Reset };
        var choice = SimRoomRun.FindChoice(user, request.Location, request.Event, request.SelectionNumber,
            request.SelectionGroupElementId, out var roomEvent);
        if (choice is null || roomEvent is null ||
            !GameData.Instance.SimulationRoomSelectionGroupTable.TryGetValue(choice.Id, out var config) ||
            config.EventFunctionType is not (SimulationRoomEventFunctionType.Heal or SimulationRoomEventFunctionType.Damage
                or SimulationRoomEventFunctionType.Resurrection or SimulationRoomEventFunctionType.Death))
            return response;

        var teams = user.UserTeams.GetValueOrDefault((int)TeamType.SimulationRoom);
        int teamNumber = teams?.LastContentsTeamNumber ?? 1;
        if (!choice.IsDone)
        {
            var hps = SimRoomHelper.UpdateUserRemainingHps(user, teamNumber: teamNumber);
            var roster = SimRoomRun.GetRoster(user, teamNumber) ?? [];
            var eligible = hps.Where(hp => roster.Contains(hp.Csn) &&
                (config.EventFunctionType == SimulationRoomEventFunctionType.Resurrection ? hp.Hp <= 0 : hp.Hp > 0));
            int count = Math.Max(1, config.EventFunctionTargetValue);
            var targets = config.EventFunctionTargetType switch
            {
                SimulationRoomEventfunctionTargetType.All => eligible.ToArray(),
                SimulationRoomEventfunctionTargetType.Random => eligible.OrderBy(_ => Random.Shared.Next()).Take(count).ToArray(),
                // This request has no character selector. Resolve Select in roster order.
                SimulationRoomEventfunctionTargetType.Select => eligible.OrderBy(hp => Array.IndexOf(roster, hp.Csn)).Take(count).ToArray(),
                _ => []
            };
            // Simulation Room HP is expressed on a 0–10,000 scale.
            int amount = Math.Clamp(config.EventFunctionValue, 0, SimRoomRun.FullHp);

            foreach (var hp in targets)
            {
                hp.Hp = config.EventFunctionType switch
                {
                    SimulationRoomEventFunctionType.Heal => (int)Math.Min(SimRoomRun.FullHp, hp.Hp + amount),
                    SimulationRoomEventFunctionType.Damage => hp.Hp > amount ? (int)(hp.Hp - amount) : -1,
                    SimulationRoomEventFunctionType.Resurrection => (int)Math.Clamp(amount, 1, SimRoomRun.FullHp),
                    _ => -1
                };
                choice.ChangedHps.Add(new SimRoomCharacterHp { Csn = hp.Csn, Hp = hp.Hp });
            }
            SimRoomRun.CompleteChoice(user, roomEvent, choice);
            JsonDb.Save();
        }
        response.ChangedHps.AddRange(choice.ChangedHps.Select(hp => new NetSimRoomCharacterHp { Csn = hp.Csn, Hp = hp.Hp }));
        SimRoomRun.AddTeam(user, teamNumber, response.Teams);
        response.Result = SimRoomResult.Success;
        return response;
    }
}
