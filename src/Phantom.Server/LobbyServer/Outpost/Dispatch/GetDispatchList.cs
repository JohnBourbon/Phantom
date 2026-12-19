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
            RefreshBoard(user);

            PopulateBoardResponse(user, response.DispatchList, response.SelectableDispatchList);
            response.DispatchResetCount = user.DispatchResetCount;
            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }

    internal static void PopulateBoardResponse(User user, ICollection<NetUserDispatchData> regular,
        ICollection<NetSelectableDispatchData> selectable)
    {
        var table = GameData.Instance.DispatchTable;
        foreach (var entry in (user.UserDispatchData.dispatchDatas ?? [])
                     .OrderByDescending(entry => entry.IsRun).DistinctBy(entry => entry.Tid))
        {
            if (!table.TryGetValue(entry.Tid, out var mission))
                continue;

            if (mission.SelectType != SelectType.Select)
            {
                regular.Add(entry);
                continue;
            }

            var savedSelection = user.SelectableDispatchData.LastOrDefault(selection =>
                entry.IsRun != 0 && selection.SelectTid == entry.Tid && selection.SelectSlotId > 0);
            selectable.Add(new NetSelectableDispatchData
            {
                DispatchGroupId = savedSelection?.DispatchGroupId ?? mission.DispatchGradeId,
                SelectTid = entry.Tid,
                SelectSlotId = savedSelection?.SelectSlotId ?? mission.SelectOrder,
                IsRun = entry.IsRun != 0,
                StartAt = entry.StartAt,
                EndAt = entry.EndAt
            });
        }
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
