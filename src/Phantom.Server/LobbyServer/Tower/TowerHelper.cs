using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Team;
using Phantom.Server.Models;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Tower;

public class TowerHelper
{
    internal const int DailyManufacturerClearLimit = 3;

    private static readonly Dictionary<CorporationTowerType, Trigger> TowerClearTriggers = new()
    {
        [CorporationTowerType.ELYSION] = Trigger.TowerElysionClear,
        [CorporationTowerType.MISSILIS] = Trigger.TowerMissilisClear,
        [CorporationTowerType.TETRA] = Trigger.TowerTetraClear,
        [CorporationTowerType.OVERSPEC] = Trigger.TowerOverspecClear,
        [CorporationTowerType.ALL] = Trigger.TowerBasicClear,
    };

    private static int GetMaxFloor(CorporationTowerType type) => GameData.Instance.towerTable.Values
            .Where(t => t.Type == type)
            .Select(t => t.Floor)
            .DefaultIfEmpty(0)
            .Max();

    private static HashSet<int> GetClearedFloors(User user, CorporationTowerType type)
    {
        // AddTrigger persists to SQL; User.Triggers is the obsolete JSON history.
        using var context = GameContext.CreateNew();
        var trigger = TowerClearTriggers[type];
        return context.Triggers
            .Where(x => x.UserId == user.ID && x.Type == trigger && x.Value >= 1)
            .Select(x => x.ConditionId)
            .ToHashSet();
    }
    
    internal static int RemainingClears(User user, CorporationTowerType type) =>
        DailyManufacturerClearLimit - Math.Clamp(user.ResetableData.TowerCount.GetValueOrDefault(type),
            0, DailyManufacturerClearLimit);

    private static bool CanPlayFloor(User user, int towerId, out TowerRecord record)
    {
        record = null!;
        var table = GameData.Instance.towerTable;
        if (!table.TryGetValue(towerId, out var floor) || floor.Floor < 1 ||
            !TowerClearTriggers.ContainsKey(floor.Type))
            return false;

        int savedFloor = user.TowerProgress.GetValueOrDefault(floor.Type);
        if (floor.Floor <= savedFloor ||
            (floor.Type != CorporationTowerType.ALL && RemainingClears(user, floor.Type) == 0))
            return false;

        var clearedFloors = GetClearedFloors(user, floor.Type);
        if (clearedFloors.Contains(towerId))
            return false;

        if (floor.Floor > savedFloor + 1)
        {
            var previousFloor = table.Values.FirstOrDefault(t => t.Type == floor.Type && t.Floor == floor.Floor - 1);
            if (previousFloor == null || !clearedFloors.Contains(previousFloor.Id))
                return false;
        }

        record = floor;
        return true;
    }

    internal static bool TryEnter(User user, int towerId, int teamNumber, long clientTime)
    {
        lock (user)
        {
            user.ResetDataIfNeeded();
            if (!CanPlayFloor(user, towerId, out var floor))
                return false;

            var teamType = floor.Type switch
            {
                CorporationTowerType.ALL => TeamType.TowerBase,
                CorporationTowerType.ELYSION => TeamType.TowerElysion,
                CorporationTowerType.MISSILIS => TeamType.TowerMissilis,
                CorporationTowerType.TETRA => TeamType.TowerTetra,
                CorporationTowerType.OVERSPEC => TeamType.TowerOverspec,
                _ => TeamType.None
            };
            if (!SupportCharacterUsage.TryConsume(user, teamType, towerId, teamNumber, clientTime, out bool consumed))
                return false;

            var attempt = new TowerAttempt(towerId, teamNumber);
            if (user.ResetableData.PendingTowerAttempt == attempt)
            {
                if (consumed)
                    JsonDb.Save();
                return true;
            }

            user.AddTrigger(Trigger.TowerAllStart, 1);
            user.ResetableData.PendingTowerAttempt = attempt;
            JsonDb.Save();
            return true;
        }
    }

    internal static NetRewardData? Finish(User user, int towerId, int teamNumber, bool won)
    {
        lock (user)
        {
            user.ResetDataIfNeeded();
            var data = user.ResetableData;
            if (data.PendingTowerAttempt != new TowerAttempt(towerId, teamNumber))
                return null;

            NetRewardData? reward = null;
            if (won && CanPlayFloor(user, towerId, out var floor))
            {
                reward = RewardUtils.RegisterRewardsForUser(user, floor.RewardId);
                user.TowerProgress[floor.Type] = floor.Floor;
                if (floor.Type != CorporationTowerType.ALL)
                    data.TowerCount[floor.Type] = data.TowerCount.GetValueOrDefault(floor.Type) + 1;
                user.AddTrigger(TowerClearTriggers[floor.Type], 1, towerId);
            }

            data.PendingTowerAttempt = null;
            JsonDb.Save();
            return reward;
        }
    }

    public static NetRewardData SkipTowerFloors(User user, int towerId, out List<(Trigger Type, int Value, int ConditionId)> triggersToAdd)
    {
        if (!GameData.Instance.towerTable.TryGetValue(towerId, out TowerRecord? record))
            throw new Exception("unable to find tower with Id " + towerId);

        int maxFloor = GetMaxFloor(record.Type);

        if (record.Floor < 1 || record.Floor > maxFloor)
            throw new Exception($"invalid floor {record.Floor} for {record.Type} (max={maxFloor})");

        user.TowerProgress.TryGetValue(record.Type, out int progress);

        if (progress >= maxFloor)
            throw new Exception($"tower {record.Type} already fully cleared (progress={progress}, max={maxFloor})");

        var clearedFloors = GetClearedFloors(user, record.Type);
        if (clearedFloors.Contains(towerId))
            throw new Exception("floor already cleared");

        NetRewardData totalReward = new NetRewardData();
        int totalFloorsCleared = 0;
        triggersToAdd = new List<(Trigger, int, int)>();

        int startFloor = progress + 1;

        var floorsToSkip = GameData.Instance.towerTable.Values
            .Where(t => t.Type == record.Type
                && t.Floor >= startFloor
                && t.Floor <= record.Floor
                && !clearedFloors.Contains(t.Id))
            .OrderBy(t => t.Floor)
            .ToList();

        if (floorsToSkip.Count != record.Floor - progress)
            throw new Exception($"tower table has gaps for {record.Type} between {startFloor} and {record.Floor}");

        Console.WriteLine($"Skipping mode - Completing floors {startFloor} to {record.Floor}");

        foreach (var floor in floorsToSkip)
        {
            RewardRecord floorReward = GameData.Instance.GetRewardTableEntry(floor.RewardId)
                ?? throw new Exception($"failed to get reward for floor {floor.Floor}");

            var reward = RewardUtils.RegisterRewardsForUser(user, floorReward);

            totalReward.UserItems.AddRange(reward.UserItems);
            totalReward.Currency.AddRange(reward.Currency);

            triggersToAdd.Add((TowerClearTriggers[floor.Type], 1, floor.Id));

            totalFloorsCleared++;
            Console.WriteLine($"Completed floor {floor.Floor} - Reward added");
        }

        user.TowerProgress[record.Type] = record.Floor;

        if (record.Type is not CorporationTowerType.ALL)
            user.ResetableData.TowerCount[record.Type] += totalFloorsCleared;

        Console.WriteLine($"Total floors cleared: {totalFloorsCleared}");

        foreach (var currency in totalReward.Currency.GroupBy(c => c.Type))
            Console.WriteLine($"Currency {currency.Key}: {currency.Sum(c => c.Value)}");

        return totalReward;
    }
}
