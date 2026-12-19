using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost;

internal static class OutpostLayout
{
    private const long InitialTimestamp = 638549982076760660;
    private static readonly Dictionary<int, int> InitialBuildings = new()
    {
        [1] = 22401,
        [4] = 22701,
        [5] = 22801,
        [6] = 22901,
        [7] = 23001,
        [3] = 23101,
        [2] = 23201,
        [9] = 23301,
        [8] = 23401,
        [10] = 23501,
        [38] = 33601
    };

    internal static bool IsFixedBuilding(int buildingId) => InitialBuildings.ContainsValue(buildingId);

    internal static bool IsEditableSlot(int slotId) => slotId > 0 && !InitialBuildings.ContainsKey(slotId);

    internal static NetUserOutpostData[] GetSnapshot(User user)
    {
        lock (user)
        {
            EnsureInitialized(user);
            long now = DateTime.UtcNow.Ticks;
            bool changed = false;
            foreach (var building in user.OutpostBuildings)
                changed |= TryComplete(building, now, user.CompleteOutpostConstructionOnLoad);

            if (changed)
                JsonDb.Save();

            return user.OutpostBuildings.Select(building => building.Clone()).ToArray();
        }
    }

    // Call with the user lock held.
    internal static bool TryComplete(NetUserOutpostData building, long now, bool completeEarly = false)
    {
        if (building.IsDone || building.CompleteAt <= 0 || building.StartAt > now ||
            (building.CompleteAt > now && !completeEarly))
            return false;

        building.CompleteAt = Math.Min(building.CompleteAt, now);
        building.IsDone = true;
        return true;
    }

    // Call with the user lock held.
    internal static void EnsureInitialized(User user)
    {
        if (user.OutpostBuildings is { Count: > 0 })
            return;

        user.OutpostBuildings = InitialBuildings.Select(entry => new NetUserOutpostData
        {
            SlotId = entry.Key,
            BuildingId = entry.Value,
            IsDone = true,
            StartAt = InitialTimestamp,
            CompleteAt = InitialTimestamp
        }).ToList();
        JsonDb.Save();
    }
}
