using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/practice/close")]
public class ClosePractice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // int RaidId, int RaidLevel
        var req = await ReadData<ReqCloseSoloRaidPractice>();
        var user = GetUser();
        ResCloseSoloRaidPractice response = new()
        {
            PeriodResult = SoloRaidPeriodResult.Success
        };

        lock (user)
        {
            try
            {
                SoloRaidHelper.CloseSoloRaid(user, req.RaidId, req.RaidLevel, SoloRaidType.Practice);
            }
            catch (Exception ex)
            {
                response.PeriodResult = SoloRaidPeriodResult.Failure;
                Logging.WriteLine($"CloseSoloRaidPractice Error: {ex.Message}", LogType.Error);
            }
        }

        await WriteDataAsync(response);
    }
}