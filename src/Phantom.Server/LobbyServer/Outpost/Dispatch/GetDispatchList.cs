using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost.Dispatch;

[GameRequest("/outpost/dispatch/get")]
public class GetDispatchList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetDispatchList>();
        User user = GetUser();
        ResGetDispatchList response = new();

        lock (user)
        {
            DispatchHelper.SyncDispatchLevel(user);
            var board = user.UserDispatchData;
            var data = GameData.Instance;
            int today = user.GetDateDay();
            bool newDay = board.Today != today;
            board.dispatchDatas ??= [];

            if (newDay || board.RefreshForAcademy || !StoredListIsUsable(board.dispatchDatas))
            {
                if (newDay)
                {
                    user.DispatchClearList.Clear();
                    user.DispatchResetCount = 0;
                }

                board.Today = today;
                board.RefreshForAcademy = false;
                board.dispatchDatas.RemoveAll(entry => entry.IsRun == 0);
                var activeIds = board.dispatchDatas.Select(entry => entry.Tid).ToHashSet();
                user.SelectableDispatchData.RemoveAll(entry => !activeIds.Contains(entry.SelectTid));
            }

            var existingMissions = board.dispatchDatas.Select(entry => entry.Tid).Concat(user.DispatchClearList)
                .Distinct()
                .Select(id => data.DispatchTable.GetValueOrDefault(id))
                .OfType<DispatchRecord>()
                .ToArray();
            var usedGroups = existingMissions.Select(mission => mission.DispatchGroup).ToHashSet();
            DateTime now = DateTime.UtcNow;

            AddMissions(DispatchType.Dispatch, user.DispatchLv);
            AddMissions(DispatchType.DispatchCollection, user.DispatchCollectionLv);
            AddMissions(DispatchType.DispatchFavorite, user.DispatchFavoriteLv);

            void AddMissions(DispatchType type, int level)
            {
                if (level <= 0)
                    return;

                var settings = data.DispatchBoardTable.Values.FirstOrDefault(
                    row => row.DispatchType == type && row.DispatchBoardLv == level);
                if (settings?.DispatchList == null)
                    return;

                int bonus = type == DispatchType.Dispatch ? user.GetInfraCoreDispatchBonus() : 0;
                int remaining = settings.DispatchMax + bonus - existingMissions.Count(mission => mission.DispatchType == type);
                while (remaining > 0)
                {
                    var candidates = settings.DispatchList
                        .Where(group => !usedGroups.Contains(group.DispatchGroup) && group.DispatchProb > 0)
                        .ToList();
                    var selectedGroup = DispatchHelper.SelectItemByProbability(candidates, group => group.DispatchProb);
                    if (selectedGroup == null)
                        break;

                    usedGroups.Add(selectedGroup.DispatchGroup);
                    var missions = data.DispatchTable.Values.Where(mission =>
                        mission.DispatchType == type && mission.DispatchGroup == selectedGroup.DispatchGroup).ToArray();
                    if (missions.Length == 0)
                        continue;

                    var selected = missions[Random.Shared.Next(missions.Length)];
                    board.dispatchDatas.Add(new NetUserDispatchData
                    {
                        Tid = selected.Id,
                        IsRun = 0,
                        StartAt = now.Ticks,
                        EndAt = now.AddMinutes(selected.TimeMin).Ticks
                    });
                    remaining--;
                }
            }

            response.DispatchList.AddRange(board.dispatchDatas
                .Where(entry => data.DispatchTable.ContainsKey(entry.Tid))
                .OrderByDescending(entry => entry.IsRun)
                .DistinctBy(entry => data.DispatchTable[entry.Tid].DispatchGroup));
            response.DispatchResetCount = user.DispatchResetCount;
            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }

    private static bool StoredListIsUsable(List<NetUserDispatchData> entries)
    {
        var table = GameData.Instance.DispatchTable;
        HashSet<int> groups = [];
        return entries.All(entry =>
            table.TryGetValue(entry.Tid, out var record) && groups.Add(record.DispatchGroup));
    }
}
