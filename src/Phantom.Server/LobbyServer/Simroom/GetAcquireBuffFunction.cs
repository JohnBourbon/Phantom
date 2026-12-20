using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/getacquirebufffunction")]
public class GetAcquireBuffFunction : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetSimRoomAcquireBuffFunction>();
        var user = GetUser();
        var response = new ResGetSimRoomAcquireBuffFunction { Result = SimRoomResult.Reset };
        lock (user)
        {
            user.ResetDataIfNeeded();
            var choice = SimRoomRun.FindChoice(user, request.Location, request.Event,
                request.SelectionNumber, request.SelectionGroupElementId, out var roomEvent);
            if (choice is not null && roomEvent is not null &&
                GameData.Instance.SimulationRoomSelectionGroupTable.TryGetValue(choice.Id, out var config) &&
                config.EventFunctionType == SimulationRoomEventFunctionType.GainBuff)
            {
                if (!choice.IsDone && choice.RandomBuff == 0)
                {
                    var activeBuffs = SimRoomRun.ActiveBuffs(user.ResetableData.SimRoomData).ToHashSet();
                    var candidates = GameData.Instance.SimulationRoomBuffTable.Values.Where(buff =>
                        !activeBuffs.Contains(buff.Id) &&
                        (config.EventFunctionValueType switch
                        {
                            SimulationRoomEventfunctionValueType.Grade => (int)buff.Grade == config.EventFunctionValue,
                            SimulationRoomEventfunctionValueType.MainTarget => (int)buff.MainTarget == config.EventFunctionValue,
                            SimulationRoomEventfunctionValueType.BubbleType => (int)buff.BubbleType == config.EventFunctionValue,
                            _ => true
                        })).ToArray();
                    if (candidates.Length > 0)
                    {
                        choice.RandomBuff = candidates[Random.Shared.Next(candidates.Length)].Id;
                        SimRoomRun.SelectOption(user, roomEvent, choice.SelectionNumber);
                    }
                    else
                    {
                        SimRoomRun.CompleteChoice(user, roomEvent, choice);
                    }
                    JsonDb.Save();
                }
                response.Result = SimRoomResult.Success;
                response.RandomBuff = choice.RandomBuff;
            }
        }
        await WriteDataAsync(response);
    }
}
