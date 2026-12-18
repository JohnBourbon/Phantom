using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/practice/open")]
public class OpenPractice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // ReqOpenSoloRaidPractice Fields:
        //  int RaidLevel
        //  SoloRaidDifficultyType DifficultyType
        var req = await ReadData<ReqOpenSoloRaidPractice>();
        User user = GetUser();
        ResOpenSoloRaidPractice response = new()
        {
            PeriodResult = SoloRaidPeriodResult.Success,
        };

        lock (user)
        {
            try
            {
                if (SoloRaidHelper.OpenSoloRaid(user, 0, req.RaidLevel, type: SoloRaidType.Practice) < 0)
                    response.PeriodResult = SoloRaidPeriodResult.Failure;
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