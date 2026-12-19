using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/trial/enter")]
public class EnterTrial : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqEnterSoloRaidTrial>();

        bool entered = SoloRaidHelper.EnterBattle(GetUser(), req.RaidId, req.RaidLevel, req.Team, SoloRaidType.Trial);
        ResEnterSoloRaidTrial response = new()
        {
            PeriodResult = entered ? SoloRaidPeriodResult.Success : SoloRaidPeriodResult.Failure
        };

        await WriteDataAsync(response);
    }
}