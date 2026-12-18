using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Soloraid;

[GameRequest("/soloraid/trial/setdamage")]
public class SetDamageTrial : LobbyMessage
{
    protected override async Task HandleAsync()
    {

        var req = await ReadData<ReqSetSoloRaidTrialDamage>();
        User user = GetUser();

        ResSetSoloRaidTrialDamage response = new();

        lock (user)
        {
            try
            {
                SoloRaidHelper.SetDamageTrial(user, ref response, req);
            }
            catch (Exception ex)
            {
                response.PeriodResult = SoloRaidPeriodResult.Failure;
                Logging.WriteLine($"SetDamageTrial Error: {ex.Message}", LogType.Error);
            }

            JsonDb.Save();
        }

        if (response.PeriodResult == SoloRaidPeriodResult.Success)
        {
            // Ranking reads other players under their locks, so run it after releasing this player's lock.
            try
            {
                var ranking = new ResGetSoloRaidRanking();
                SoloRaidHelper.GetSoloRaidRanking(user, ref ranking, includeLeaderboard: false);
                response.User = ranking.User;
                response.TotalUserCount = ranking.TotalUserCount;
            }
            catch (Exception ex)
            {
                Logging.WriteLine($"SetDamageTrial ranking error: {ex.Message}", LogType.Error);
            }
        }

        await WriteDataAsync(response);
    }
}
