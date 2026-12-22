namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/login/receive")]
public class EventLoginReceive : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqObtainLoginEventReward>();
        var reward = LoginStamps.Claim(GetUser(), req.EventId, req.Day);
        await WriteDataAsync(new ResObtainLoginEventReward { Reward = reward });
    }
}
