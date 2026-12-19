using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/open")]
public class Open : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // { "raidId": 1000030, "raidLevel": 1 }
        var req = await ReadData<ReqOpenSoloRaid>();
        User user = GetUser();
        ResOpenSoloRaid response = new()
        {
            PeriodResult = SoloRaidPeriodResult.Success,
        };

        lock (user)
        {
            try
            {
                int openCount = SoloRaidHelper.OpenSoloRaid(user, req.RaidId, req.RaidLevel);
                response.RaidOpenCount = Math.Max(0, openCount);
                if (openCount < 0) response.PeriodResult = SoloRaidPeriodResult.Failure;
            }
            catch (Exception ex)
            {
                response.PeriodResult = SoloRaidPeriodResult.Failure;
                Logging.WriteLine($"OpenSoloRaid error: {ex.Message}", LogType.Error);
            }

            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}