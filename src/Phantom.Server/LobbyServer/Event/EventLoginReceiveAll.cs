namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/login/allreceive")]
public class EventLoginReceiveAll : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqObtainAllLoginEventReward>();
        var reward = LoginStamps.Claim(GetUser(), req.EventId);
        await WriteDataAsync(new ResObtainAllLoginEventReward { Reward = reward });
    }
}
