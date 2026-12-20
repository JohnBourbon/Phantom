using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/proceedbufffunction")]
public class ProceedBuffFunction : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqProceedSimRoomBuffFunction>();
        var user = GetUser();
        ResProceedSimRoomBuffFunction response;
        lock (user)
            response = Apply(user, request);
        await WriteDataAsync(response);
    }

    private static ResProceedSimRoomBuffFunction Apply(User user, ReqProceedSimRoomBuffFunction request)
    {
        user.ResetDataIfNeeded();
        var response = new ResProceedSimRoomBuffFunction { Result = SimRoomResult.Reset };
        var choice = SimRoomRun.FindChoice(user, request.Location, request.Event, request.SelectionNumber,
            request.SelectionGroupElementId, out var roomEvent);
        var data = GameData.Instance;
        if (choice is null || roomEvent is null ||
            !data.SimulationRoomSelectionGroupTable.TryGetValue(choice.Id, out var config))
            return response;

        if (config.EventFunctionType == SimulationRoomEventFunctionType.GainBuff)
        {
            if (choice.RandomBuff > 0)
            {
                if (!choice.BuffClaimed)
                {
                    if (!SimRoomRun.TryClaimBuffOffer(user, roomEvent, choice, request.BuffToDelete))
                        return response;
                    JsonDb.Save();
                }
                response.AcquiredBuff.Add(choice.RandomBuff);
                response.DeletedBuff.AddRange(choice.DeletedBuffs);
            }
            else if (!choice.IsDone)
            {
                return response;
            }

            response.Result = SimRoomResult.Success;
            return response;
        }

        if (config.EventFunctionType is not (SimulationRoomEventFunctionType.DeleteBuff or SimulationRoomEventFunctionType.ChangeBuff
                or SimulationRoomEventFunctionType.UpgradeBuff or SimulationRoomEventFunctionType.ChangeBubble))
            return response;

        var room = user.ResetableData.SimRoomData;
        if (!choice.IsDone)
        {
            var eligible = SimRoomRun.ActiveBuffs(room).Where(data.SimulationRoomBuffTable.ContainsKey).ToArray();
            int selected = config.EventFunctionTargetType switch
            {
                SimulationRoomEventfunctionTargetType.Random when eligible.Length > 0 => eligible[Random.Shared.Next(eligible.Length)],
                SimulationRoomEventfunctionTargetType.Select when eligible.Contains(request.BuffToDelete) => request.BuffToDelete,
                _ => 0
            };
            var targets = config.EventFunctionTargetType == SimulationRoomEventfunctionTargetType.All
                ? eligible : selected > 0 ? new[] { selected } : Array.Empty<int>();

            if (targets.Length == 0 && eligible.Length > 0 && config.EventFunctionTargetType == SimulationRoomEventfunctionTargetType.Select)
                return response;

            foreach (int id in targets)
            {
                var current = data.SimulationRoomBuffTable[id];
                var activeBuffs = SimRoomRun.ActiveBuffs(room).ToHashSet();
                var replacements = data.SimulationRoomBuffTable.Values.Where(buff => !activeBuffs.Contains(buff.Id));
                int replacement = config.EventFunctionType switch
                {
                    SimulationRoomEventFunctionType.UpgradeBuff => replacements
                        .Where(buff => buff.GroupId == current.GroupId && buff.BubbleType == current.BubbleType &&
                            (int)buff.Grade > (int)current.Grade)
                        .OrderBy(buff => buff.Grade).ThenBy(buff => buff.Id).Select(buff => buff.Id).FirstOrDefault(),
                    SimulationRoomEventFunctionType.ChangeBubble => replacements
                        .Where(buff => buff.GroupId == current.GroupId && buff.Grade == current.Grade &&
                            buff.BubbleType != current.BubbleType &&
                            (config.EventFunctionValueType != SimulationRoomEventfunctionValueType.BubbleType ||
                                (int)buff.BubbleType == config.EventFunctionValue))
                        .OrderBy(_ => Random.Shared.Next()).Select(buff => buff.Id).FirstOrDefault(),
                    SimulationRoomEventFunctionType.ChangeBuff => replacements
                        .Where(buff => buff.Grade == current.Grade)
                        .OrderBy(_ => Random.Shared.Next()).Select(buff => buff.Id).FirstOrDefault(),
                    _ => 0
                };

                if (replacement > 0 || config.EventFunctionType == SimulationRoomEventFunctionType.DeleteBuff)
                {
                    SimRoomRun.RemoveActiveBuff(room, id);
                    choice.DeletedBuffs.Add(id);
                }
                if (replacement > 0)
                {
                    room.Buffs.Add(replacement);
                    choice.AcquiredBuffs.Add(replacement);
                }
            }
            SimRoomRun.CompleteChoice(user, roomEvent, choice);
            JsonDb.Save();
        }

        response.DeletedBuff.AddRange(choice.DeletedBuffs);
        response.AcquiredBuff.AddRange(choice.AcquiredBuffs);
        response.Result = SimRoomResult.Success;
        return response;
    }
}
