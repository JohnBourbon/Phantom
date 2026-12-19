using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/enter")]
public class Enter : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqEnterSoloRaid>();

        bool entered = SoloRaidHelper.EnterBattle(GetUser(), req.RaidId, req.RaidLevel, req.Team, SoloRaidType.Normal);
        ResEnterSoloRaid response = new()
        {
            PeriodResult = entered ? SoloRaidPeriodResult.Success : SoloRaidPeriodResult.Failure
        };

        await WriteDataAsync(response);
    }
}