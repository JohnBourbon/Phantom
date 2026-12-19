using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

internal static class EdenActions
{
    internal static void Record(User user, Action<RebuildEdenData> action)
    {
        lock (user)
        {
            var state = EdenGame.State(user);
            if (state.LastEntryRecordedDay < 0)
                return;
            action(state);
            JsonDb.Save();
        }
    }

    internal static void Advance(RebuildEdenData state, EventRebuildEdenMissionType type, int subject = 0, int detail = 0)
    {
        foreach (var mission in state.MissionDatas.Values)
        {
            var config = GameData.Instance.EventRebuildEdenMissionTable.GetValueOrDefault(mission.MissionId);
            if (config == null || config.MissionType != type || mission.IsReceived ||
                mission.VerifiedProgress >= config.TargetCount)
                continue;

            var conditions = config.ConditionValue;
            if (conditions is { Count: > 0 } && conditions[0] != 0 && conditions[0] != subject)
                continue;
            if (conditions is { Count: > 1 })
            {
                if (conditions.Count != 2)
                    continue;
                bool matches = type switch
                {
                    EventRebuildEdenMissionType.FacilityEnhance => detail >= conditions[1],
                    EventRebuildEdenMissionType.UnitAssign => conditions[1] == 0 || detail == conditions[1],
                    _ => false
                };
                if (!matches)
                    continue;
            }

            mission.VerifiedProgress++;
        }
    }

    private static string Slot(NetRebuildEdenBuildingInfo building) => $"{building.Floor}:{building.Index}";

    internal static void Build(RebuildEdenData state, NetRebuildEdenBuildingInfo? building)
    {
        if (building == null || building.BuildingId <= 0 || building.Index < 0 ||
            !GameData.Instance.EventRebuildEdenBuildSetupTable.TryGetValue(building.BuildingId, out var config) ||
            (config.BuildLimitCount > 0 &&
                state.Buildings.Values.Count(x => x.BuildingId == building.BuildingId) >= config.BuildLimitCount))
            return;

        if (state.Buildings.TryAdd(Slot(building), new EdenBuildingActionState { BuildingId = building.BuildingId }))
            Advance(state, EventRebuildEdenMissionType.FacilityConstruct, building.BuildingId);
    }

    internal static void Destroy(RebuildEdenData state, NetRebuildEdenBuildingInfo? building)
    {
        if (FindBuilding(state, building) != null &&
            GameData.Instance.EventRebuildEdenBuildSetupTable[building!.BuildingId].CanDestruct)
            state.Buildings.Remove(Slot(building));
    }

    internal static void Upgrade(RebuildEdenData state, NetRebuildEdenBuildingInfo? building, int level)
    {
        var saved = FindBuilding(state, building);
        if (saved == null || level != saved.Level + 1 ||
            level > GameData.Instance.EventRebuildEdenBuildSetupTable[saved.BuildingId].MaxLevel)
            return;
        saved.Level = level;
        Advance(state, EventRebuildEdenMissionType.FacilityEnhance, saved.BuildingId, level);
    }

    internal static void Hire(RebuildEdenData state, int unitId)
    {
        if (GameData.Instance.EventRebuildEdenUnitTable.ContainsKey(unitId) && state.HiredUnits.Add(unitId))
            Advance(state, EventRebuildEdenMissionType.UnitHire, unitId);
    }

    internal static void Fire(RebuildEdenData state, int unitId)
    {
        if (!GameData.Instance.EventRebuildEdenUnitTable.TryGetValue(unitId, out var unit) ||
            !unit.CanFire || !state.HiredUnits.Remove(unitId))
            return;
        foreach (var building in state.Buildings.Values.Where(x => x.UnitId == unitId))
            building.UnitId = 0;
    }

    internal static void Assign(RebuildEdenData state, NetRebuildEdenBuildingInfo? building, int unitId,
        NetRebuildEdenBuildingInfo? removedBuilding)
    {
        var saved = FindBuilding(state, building);
        if (saved == null || !GameData.Instance.EventRebuildEdenBuildSetupTable[saved.BuildingId].UnitPlacement ||
            saved.UnitId == unitId || (unitId != 0 && !state.HiredUnits.Contains(unitId)))
            return;

        var previous = FindBuilding(state, removedBuilding);
        if (unitId != 0 && state.Buildings.Values.Any(x => x != previous && x.UnitId == unitId))
            return;
        if (previous != null && previous.UnitId == unitId)
            previous.UnitId = 0;
        saved.UnitId = unitId;
        if (unitId != 0)
            Advance(state, EventRebuildEdenMissionType.UnitAssign, unitId, saved.BuildingId);
    }

    internal static void Dispatch(RebuildEdenData state, int id, NetRebuildEdenDispatchResult result, string receipt)
    {
        if (!GameData.Instance.EventRebuildEdenDispatchTable.TryGetValue(id, out var dispatch) ||
            !Enum.IsDefined(result) || !state.DispatchPackets.Add(receipt) ||
            (dispatch.IsOnce && !state.OneTimeDispatches.Add(id)))
            return;

        Advance(state, EventRebuildEdenMissionType.DispatchCount, id);
    }

    private static EdenBuildingActionState? FindBuilding(RebuildEdenData state, NetRebuildEdenBuildingInfo? building)
    {
        if (building != null && state.Buildings.TryGetValue(Slot(building), out var saved) &&
            saved.BuildingId == building.BuildingId)
            return saved;
        return null;
    }
}
