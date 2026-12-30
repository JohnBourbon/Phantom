namespace Phantom.Server.LobbyServer.Arena;

[GameRequest("/arena/special/get")]
public class GetSpecialArena : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetSpecialArena>();
        var user = GetUser();
        await WriteDataAsync(new ResGetSpecialArena
        {
            Server = ArenaOverview.ServerId,
            User = ArenaOverview.Player(user),
            Schedules = { ArenaOverview.SpecialSeason(DateTime.UtcNow) }
        });
    }
}
