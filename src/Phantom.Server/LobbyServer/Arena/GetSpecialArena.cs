using Google.Protobuf.WellKnownTypes;

namespace Phantom.Server.LobbyServer.Arena;

[GameRequest("/arena/special/get")]
public class GetSpecialArena : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetSpecialArena req = await ReadData<ReqGetSpecialArena>();
        User user = GetUser();

        ResGetSpecialArena response = new()
        {
            SpecialArenaCount = UnavailableArena.SpecialPlayCount,
            BanInfo = new NetArenaBanInfo() { Description = "Not Implemented", StartAt = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow), EndAt = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow.AddYears(10)) },
            User = new NetArenaData() { User = LobbyHandler.CreateWholeUserDataFromDbUser(user) }
        };

        await WriteDataAsync(response);
    }
}
