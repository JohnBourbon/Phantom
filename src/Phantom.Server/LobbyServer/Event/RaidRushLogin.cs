using Google.Protobuf;
using Phantom.Server.Protos.RaidRush;

namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/raidrush/login/receive")]
public sealed class RaidRushLoginReceive : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqObtainLoginEventReward>();
        var user = GetUser();
        // The 155 client sends only field 1 (the day) when claiming from the Raid Rush calendar.
        int day = request.EventId == RaidRushNavigation.LoginEventId ? request.Day
            : request.Day == 0 ? request.EventId : 0;
        var reward = day > 0
            ? LoginStamps.Claim(user, RaidRushNavigation.LoginEventId, day)
            : new NetRewardData();
        await WriteDataAsync(new RaidRushLoginClaimResponse { Reward = reward.ToByteString() });
    }
}

[GameRequest("/event/raidrush/login/allreceive")]
public sealed class RaidRushLoginReceiveAll : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqObtainAllLoginEventReward>();
        var user = GetUser();
        int day = 0;
        var reward = request.EventId == RaidRushNavigation.LoginEventId
            ? LoginStamps.Claim(user, request.EventId, null, out day)
            : new NetRewardData();
        await WriteDataAsync(new RaidRushLoginClaimAllResponse { Reward = reward.ToByteString(), Day = day });
    }
}
