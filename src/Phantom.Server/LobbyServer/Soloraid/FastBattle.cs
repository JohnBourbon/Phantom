using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/fastbattle")]
public class FastBattle : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqFastBattleSoloRaid>();
        var user = GetUser();
        ResFastBattleSoloRaid response = new();

        lock (user)
        {
            try
            {
                SoloRaidHelper.FastBattle(user, ref response, req.RaidId, req.RaidLevel, req.ClearCount);
            }
            catch (Exception e)
            {
                response.PeriodResult = SoloRaidPeriodResult.Failure;
                Logging.WriteLine($"FastBattle Error {e.Message}");
            }
        }

        await WriteDataAsync(response);
    }
}