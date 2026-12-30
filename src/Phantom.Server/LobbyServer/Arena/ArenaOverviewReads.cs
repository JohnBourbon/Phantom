using Google.Protobuf;

namespace Phantom.Server.LobbyServer.Arena;

// Navigation reads can return empty lists while Arena battles are unavailable.
public abstract class ArenaOverviewRead<TRequest, TResponse> : LobbyMessage
    where TRequest : IMessage, new()
    where TResponse : IMessage, new()
{
    protected override async Task HandleAsync()
    {
        await ReadData<TRequest>();
        _ = GetUser();
        await WriteDataAsync(CreateResponse());
    }

    protected virtual TResponse CreateResponse() => new();
}

[GameRequest("/arena/getenemylist")]
public sealed class ArenaEnemyList : ArenaOverviewRead<ReqGetArenaEnemyList, ResGetArenaEnemyList>
{
}

[GameRequest("/arena/special/getenemylist")]
public sealed class SpecialArenaEnemyList : ArenaOverviewRead<ReqGetSpecialArenaEnemyList, ResGetSpecialArenaEnemyList>
{
}

[GameRequest("/arena/champion/grouplist", "/arena/champion/group", "/arena/champion/getgrouplist", "/arena/champion/group/list", "/arena/champion/getgroup")]
public sealed class ChampionArenaGroupList : ArenaOverviewRead<ReqGetChampionArenaGroupList, ResGetChampionArenaGroupList>
{
    protected override ResGetChampionArenaGroupList CreateResponse() => new() { ChampionArenaContentsState = ChampionArenaContentsState.Success };
}

[GameRequest("/arena/champion/groupresult", "/arena/champion/getgroupresult", "/arena/champion/group/result", "/arena/champion/getgroupresultlist", "/arena/champion/group/result/list", "/arena/champion/groupresultlist")]
public sealed class ChampionArenaGroupResults : ArenaOverviewRead<ReqGetChampionArenaGroupResultList, ResGetChampionArenaGroupResultList>
{
    protected override ResGetChampionArenaGroupResultList CreateResponse() => new() { ChampionArenaContentsState = ChampionArenaContentsState.Success };
}

[GameRequest("/arena/champion/matchlist", "/arena/champion/match", "/arena/champion/getmatch", "/arena/champion/match/list", "/arena/champion/getmatchlist")]
public sealed class ChampionArenaMatches : ArenaOverviewRead<ReqChampionArenaMatchList, ResChampionArenaMatchList>
{
    protected override ResChampionArenaMatchList CreateResponse() => new() { TournamentGroup = 1, ChampionArenaContentsState = ChampionArenaContentsState.Success };
}

[GameRequest("/arena/champion/finallist", "/arena/champion/final", "/arena/champion/getfinal", "/arena/champion/final/list", "/arena/champion/getfinallist")]
public sealed class ChampionArenaFinals : ArenaOverviewRead<ReqChampionArenaFinalList, ResChampionArenaFinalList>
{
    protected override ResChampionArenaFinalList CreateResponse() => new() { ChampionArenaContentsState = ChampionArenaContentsState.Success };
}

[GameRequest("/arena/champion/lastmatch", "/arena/champion/last/match", "/arena/champion/getlastmatch")]
public sealed class ChampionArenaLastMatch : ArenaOverviewRead<ReqChampionArenaLastMatch, ResChampionArenaLastMatch>
{
}
