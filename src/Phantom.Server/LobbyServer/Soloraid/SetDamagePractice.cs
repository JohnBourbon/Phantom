using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/practice/setdamage")]
public class SetDamagePractice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetSoloRaidPracticeDamage>();
        var user = GetUser();
        ResSetSoloRaidPracticeDamage response = new()
        {
            Info = new NetPracticeSoloRaid { Level = req.RaidLevel },
            JoinData = new NetSoloRaidJoinData()
        };

        lock (user)
        {
            try
            {
                SoloRaidHelper.SetDamagePractice(user, ref response, req);
            }
            catch (Exception ex)
            {
                response.PeriodResult = SoloRaidPeriodResult.Failure;
                Logging.WriteLine($"SetDamagePractice Error: {ex.Message}", LogType.Error);
            }

            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}