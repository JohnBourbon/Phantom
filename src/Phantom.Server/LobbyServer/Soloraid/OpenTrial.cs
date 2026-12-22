using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/trial/open")]
public class OpenTrial : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // { "raidLevel": 8 }
        var req = await ReadData<ReqOpenSoloRaidTrial>();
        User user = GetUser();
        ResOpenSoloRaidTrial response = new()
        {
            PeriodResult = SoloRaidPeriodResult.Success,
            RaidOpenCount = 1,
        };

        lock (user)
        {
            try
            {
                int openCount = SoloRaidHelper.OpenSoloRaid(user, 0, req.RaidLevel, type: SoloRaidType.Trial);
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