using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Tower;

[GameRequest("/tower/gettowerdata")]
public class GetTowerData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetTowerData>();
        ResGetTowerData response = new();
        User user = GetUser();

        // Tower Schedules
        var towerSchedules = new Dictionary<CorporationTowerType, NetSchedule>
        {
            [CorporationTowerType.ELYSION] = new() { DayOfWeek = new() { DayOfWeeks = { 1, 4, 6 }, StartTime = 720000000000, Duration = 863990000000 } },
            [CorporationTowerType.MISSILIS] = new() { DayOfWeek = new() { DayOfWeeks = { 2, 5, 6 }, StartTime = 720000000000, Duration = 863990000000 } },
            [CorporationTowerType.TETRA] = new() { DayOfWeek = new() { DayOfWeeks = { 0, 3, 6 }, StartTime = 720000000000, Duration = 863990000000 } },
            [CorporationTowerType.OVERSPEC] = new() { DayOfWeek = new() { DayOfWeeks = { 2, 6 }, StartTime = 720000000000, Duration = 863990000000 } },
            [CorporationTowerType.ALL] = new() { AllTime = new() }
        };

        lock (user)
        {
            user.ResetDataIfNeeded();
            foreach (var (towerType, schedule) in towerSchedules)
            {
                response.Data.Add(new NetTowerData
                {
                    Type = (int)towerType,
                    Floor = user.TowerProgress.GetValueOrDefault(towerType),
                    RemainCount = towerType == CorporationTowerType.ALL ? 0 : TowerHelper.RemainingClears(user, towerType),
                    Schedules = { schedule }
                });
            }
        }

        await WriteDataAsync(response);
    }
}
