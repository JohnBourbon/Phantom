using Phantom.Server.Database;
using Phantom.Server.Data;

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

    internal static bool IsFixedBuilding(int buildingId) =>
        InitialBuildings.ContainsValue(BuildBuilding.GetConstructionId(buildingId));

    internal static bool IsEditableSlot(User user, int slotId)
    {
        if (slotId <= 0 || InitialBuildings.ContainsKey(slotId))
            return false;

        // Preserve access to occupied positions written by older servers.
        if (user.OutpostBuildings?.Any(building => building.SlotId == slotId) == true)
            return true;

        int academySlots = user.GetAcademyRewards(LessonType.BuildingSlot)
            .Sum(reward => Math.Max(0, reward.LessonRewardValue));
        var slots = GameData.Instance.OutpostBuildingSlots;
        if (slots.Count > 0)
        {
            var editableSlots = slots.Keys.Where(id => id > 0 && !InitialBuildings.ContainsKey(id))
                .Order().ToArray();
            int totalAcademySlots = GameData.Instance.TacticAcademyLessons.Values
                .Where(lesson => lesson.LessonType == LessonType.BuildingSlot)
                .SelectMany(lesson => lesson.LessonReward ?? [])
                .Sum(reward => Math.Max(0, reward.LessonRewardValue));
            // The slot table includes both the starting positions and the Academy unlocks.
            int startingSlots = Math.Max(0, editableSlots.Length - totalAcademySlots);
            return editableSlots.Take(startingSlots + academySlots).Contains(slotId);
        }

        int editablePosition = slotId - InitialBuildings.Keys.Count(fixedSlot => fixedSlot < slotId);
        return editablePosition <= 7 + academySlots;
    }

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

            return user.OutpostBuildings.Select(building =>
            {
                var snapshot = building.Clone();
                snapshot.BuildingId = BuildBuilding.GetConstructionId(snapshot.BuildingId);
                return snapshot;
            }).ToArray();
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
