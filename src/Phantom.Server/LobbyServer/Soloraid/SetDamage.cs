using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/setdamage")]
public class SetDamage : LobbyMessage
{
    protected override async Task HandleAsync()
    {

        var req = await ReadData<ReqSetSoloRaidDamage>();
        User user = GetUser();

        ResSetSoloRaidDamage response = new();

        lock (user)
        {
            try
            {
                SoloRaidHelper.SetDamage(user, ref response, req);
            }
            catch (Exception ex)
            {
                response.PeriodResult = SoloRaidPeriodResult.Failure;
                Logging.WriteLine($"SetDamage Error: {ex.Message}", LogType.Error);
            }

            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}