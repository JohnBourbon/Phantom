namespace Phantom.Server.LobbyServer.Arena;

[GameRequest("/arena/champion/get")]
public class GetChampion : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetChampionArena>();
        _ = GetUser();
        var badge = ArenaOverview.Champion(DateTime.UtcNow);
        await WriteDataAsync(new ResGetChampionArena
        {
            Group = 1,
            ChampionArenaContentsState = badge.ChampionArenaContentsState,
            Schedule = badge.Schedule.Clone(),
            BadgeData = badge
        });
    }
}
