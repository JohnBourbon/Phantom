using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Arena;

[GameRequest("/arena/get")]
public class GetArena : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetArena>();
        var user = GetUser();
        int defenseType = (int)TeamType.ArenaDefense;
        await WriteDataAsync(new ResGetArena
        {
            Server = ArenaOverview.ServerId,
            User = ArenaOverview.Player(user),
            DefenseTeam = user.UserTeams.GetValueOrDefault(defenseType)?.Clone()
                ?? new NetUserTeamData { Type = defenseType },
            Schedules = { ArenaOverview.RookieSeason(DateTime.UtcNow) }
        });
    }
}
