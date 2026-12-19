using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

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
            RefreshBoard(user);

            response.DispatchList.AddRange(user.UserDispatchData.dispatchDatas
                .Where(entry => GameData.Instance.DispatchTable.ContainsKey(entry.Tid))
                .OrderByDescending(entry => entry.IsRun)
                .DistinctBy(entry => entry.Tid));
            response.DispatchResetCount = user.DispatchResetCount;
            JsonDb.Save();
        }

        // Temporary diagnostic for the Favorite Item dispatch.
        if (GameData.Instance.DispatchTable.TryGetValue(40011, out var mission))
            Logging.WriteLine($"[dispatch-diag] Tid=40011 SelectType={mission.SelectType} SelectOrder={mission.SelectOrder}", LogType.Info);
        else
            Logging.WriteLine("[dispatch-diag] Tid=40011 missing from DispatchTable", LogType.Info);

        await WriteDataAsync(response);
    }

    internal static void RefreshBoard(User user, bool rerollOpenSlots = false)
    {
        DispatchHelper.SyncDispatchLevel(user);
        var board = user.UserDispatchData;
        var data = GameData.Instance;
        int today = user.GetDateDay();
        bool newDay = board.Today != today;
        board.dispatchDatas ??= [];

        if (rerollOpenSlots || newDay || board.RefreshForAcademy || !StoredListIsUsable(board.dispatchDatas))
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

        var usedMissionIds = board.dispatchDatas.Select(entry => entry.Tid)
            .Concat(user.DispatchClearList).ToHashSet();
        var existingMissions = usedMissionIds
            .Select(id => data.DispatchTable.GetValueOrDefault(id))
            .OfType<DispatchRecord>()
            .ToArray();
        var missionsByGroup = data.DispatchTable.Values
            .Where(mission => !usedMissionIds.Contains(mission.Id))
            .GroupBy(mission => (mission.DispatchType, mission.DispatchGroup))
            .ToDictionary(group => group.Key, group => group.ToList());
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
            var candidates = settings.DispatchList
                .Where(group => group.DispatchProb > 0 &&
                    missionsByGroup.ContainsKey((type, group.DispatchGroup)))
                .ToList();
            while (remaining > 0 && candidates.Count > 0)
            {
                var selectedGroup = DispatchHelper.SelectItemByProbability(candidates, group => group.DispatchProb);
                if (selectedGroup == null)
                    break;

                // A group controls the draw weight and can supply multiple distinct missions.
                var missions = missionsByGroup[(type, selectedGroup.DispatchGroup)];
                int index = Random.Shared.Next(missions.Count);
                var selected = missions[index];
                missions.RemoveAt(index);
                if (missions.Count == 0)
                    candidates.RemoveAll(group => group.DispatchGroup == selectedGroup.DispatchGroup);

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
    }

    private static bool StoredListIsUsable(List<NetUserDispatchData> entries)
    {
        var table = GameData.Instance.DispatchTable;
        HashSet<int> missionIds = [];
        return entries.All(entry =>
            table.ContainsKey(entry.Tid) && missionIds.Add(entry.Tid));
    }
}
