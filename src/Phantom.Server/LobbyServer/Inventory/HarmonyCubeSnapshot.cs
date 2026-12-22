using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Inventory;

internal static class HarmonyCubeSnapshot
{
    internal static void AddTo(User user, ICollection<NetUserHarmonyCubeData> battleCubes,
        ICollection<NetUserHarmonyCubeData> arenaCubes)
    {
        lock (user)
        {
            var knownCubes = GameData.Instance.ItemHarmonyCubeTable;
            var ownedCubes = user.Items
                .Where(item => item.Count > 0 && knownCubes.ContainsKey(item.ItemType))
                .GroupBy(item => item.ItemType)
                .ToList();
            bool repaired = false;
            foreach (var group in ownedCubes)
            {
                // Keep the most upgraded instance. For ties, keep the first saved ISN.
                var item = group.OrderByDescending(cube => cube.Level).First();
                var assignments = group
                    .SelectMany(cube => cube.CsnList.Append(cube.Csn))
                    .Where(csn => csn > 0)
                    .Distinct()
                    .ToList();

                if (group.Count() > 1 || item.Count != 1)
                {
                    item.Count = 1;
                    item.CsnList = assignments;
                    item.Csn = assignments.Contains(item.Csn) ? item.Csn : assignments.FirstOrDefault();
                    item.Position = item.Csn > 0 ? knownCubes[item.ItemType].LocationId : 0;
                    foreach (var copy in group)
                    {
                        if (copy != item)
                            user.Items.Remove(copy);
                    }
                    repaired = true;
                }

                var battleCube = new NetUserHarmonyCubeData
                {
                    Isn = item.Isn,
                    Tid = item.ItemType,
                    Lv = item.Level
                };

                // Both modes use the same owned cube. The saved character slots belong to Battle.
                arenaCubes.Add(battleCube.Clone());
                battleCube.CsnList.AddRange(assignments);
                battleCubes.Add(battleCube);
            }
            if (repaired)
                JsonDb.Save();
        }
    }
}
