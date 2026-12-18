namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/getranking")]
public class GetRanking : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetSoloRaidRanking>();

        ResGetSoloRaidRanking response = new();

        SoloRaidHelper.GetSoloRaidRanking(GetUser(), ref response);

        await WriteDataAsync(response);
    }
}