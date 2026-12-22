using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/building")]
public class BuildBuilding : LobbyMessage
{
    // Older saves used the server's catalog IDs for rows whose static-data IDs end in 01.
    internal static int GetConstructionId(int buildingId)
    {
        return buildingId % 100 == 0 && GetBuildingCost(buildingId) != null
            ? buildingId + 1
            : buildingId;
    }

    private static BuildingCost? GetBuildingCost(int buildingId)
    {
        // Existing server construction catalog.
        return buildingId switch
        {
            10100 => new BuildingCost { Gold = 500, BuildTimeMinutes = 3 },
            10200 => new BuildingCost { Gold = 800, BuildTimeMinutes = 5 },
            10300 => new BuildingCost { Gold = 1200, BuildTimeMinutes = 7 },
            10400 => new BuildingCost { Gold = 900, BuildTimeMinutes = 6 },
            10500 => new BuildingCost { Gold = 700, BuildTimeMinutes = 4 },
            10600 => new BuildingCost { Gold = 1500, BuildTimeMinutes = 8 },
            10700 => new BuildingCost { Gold = 1100, BuildTimeMinutes = 7 },
            10800 => new BuildingCost { Gold = 1300, BuildTimeMinutes = 8 },
            10900 => new BuildingCost { Gold = 1600, BuildTimeMinutes = 9 },
            11000 => new BuildingCost { Gold = 1000, BuildTimeMinutes = 6 },
            11100 => new BuildingCost { Gold = 1400, BuildTimeMinutes = 8 },
            11200 => new BuildingCost { Gold = 1800, BuildTimeMinutes = 10 },
            11300 => new BuildingCost { Gold = 800, BuildTimeMinutes = 5 },
            11400 => new BuildingCost { Gold = 2000, BuildTimeMinutes = 11 },
            11500 => new BuildingCost { Gold = 1200, BuildTimeMinutes = 7 },
            11600 => new BuildingCost { Gold = 1700, BuildTimeMinutes = 9 },
            11700 => new BuildingCost { Gold = 1300, BuildTimeMinutes = 8 },
            11800 => new BuildingCost { Gold = 900, BuildTimeMinutes = 6 },
            11900 => new BuildingCost { Gold = 2200, BuildTimeMinutes = 12 },
            12000 => new BuildingCost { Gold = 1500, BuildTimeMinutes = 9 },
            12100 => new BuildingCost { Gold = 3000, BuildTimeMinutes = 15 },
            12200 => new BuildingCost { Gold = 2800, BuildTimeMinutes = 14 },
            12300 => new BuildingCost { Gold = 1600, BuildTimeMinutes = 9 },
            23100 => new BuildingCost { Gold = 800, BuildTimeMinutes = 6 },
            23200 => new BuildingCost { Gold = 1200, BuildTimeMinutes = 8 },
            23300 => new BuildingCost { Gold = 2500, BuildTimeMinutes = 12 },
            23400 => new BuildingCost { Gold = 2000, BuildTimeMinutes = 10 },
            23500 => new BuildingCost { Gold = 1800, BuildTimeMinutes = 9 },
            _ => null
        };
    }

    protected override async Task HandleAsync()
    {
        ReqBuilding req = await ReadData<ReqBuilding>();
        User user = GetUser();
        ResBuilding response = new();

        lock (user)
        {
            int constructionId = GetConstructionId(req.BuildingId);
            BuildingCost? cost = constructionId % 100 == 1 ? GetBuildingCost(constructionId - 1) : null;
            if (cost != null && OutpostLayout.IsEditableSlot(user, req.PositionId))
            {
                OutpostLayout.EnsureInitialized(user);
                var current = user.OutpostBuildings.FirstOrDefault(
                    building => building.SlotId == req.PositionId ||
                    GetConstructionId(building.BuildingId) == constructionId);

                if (current != null)
                {
                    // A retried request for the same building and slot returns the saved timestamps.
                    if (current.SlotId == req.PositionId && GetConstructionId(current.BuildingId) == constructionId)
                    {
                        response.StartAt = current.StartAt;
                        response.CompleteAt = current.CompleteAt;
                    }
                }
                else if (user.SubtractCurrency(CurrencyType.Gold, cost.Gold))
                {
                    DateTime startTime = DateTime.UtcNow;
                    response.StartAt = startTime.Ticks;
                    response.CompleteAt = startTime.AddMinutes(cost.BuildTimeMinutes).Ticks;
                    user.OutpostBuildings.Add(new NetUserOutpostData
                    {
                        SlotId = req.PositionId,
                        BuildingId = constructionId,
                        StartAt = response.StartAt,
                        CompleteAt = response.CompleteAt
                    });
                    JsonDb.Save();
                }
            }

            response.CurrencyList.Add(new NetUserCurrencyData
            {
                Type = (int)CurrencyType.Gold,
                Value = user.GetCurrencyVal(CurrencyType.Gold)
            });
        }

        await WriteDataAsync(response);
    }

    private sealed class BuildingCost
    {
        public long Gold { get; init; }
        public int BuildTimeMinutes { get; init; }
    }
}
