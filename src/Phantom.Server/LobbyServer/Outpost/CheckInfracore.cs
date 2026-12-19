using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/infracore/check")]
public class CheckInfracore : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqCheckReceiveInfraCoreReward req = await ReadData<ReqCheckReceiveInfraCoreReward>();
        ResCheckReceiveInfraCoreReward response = new();

        User user = GetUser();

        lock (user)
            response.IsReceived = !user.GetPendingInfraCoreRewards().Any();

        await WriteDataAsync(response);
    }
}
