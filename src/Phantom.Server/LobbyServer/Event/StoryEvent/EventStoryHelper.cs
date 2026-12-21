using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Event.StoryEvent;

public static class EventStoryHelper
{
    public static int GetTicket(User user, int eventId)
    {
        lock (user)
        {
            EventHelper.GetStartDate(user, eventId);
            var charge = ResolveCharge(eventId);
            if (charge == null)
                return 0;

            int purchased = GetPurchasedTickets(user, charge.ItemId).Sum(item => item.Count);
            var pool = GetPool(user, charge, purchased);
            return checked(pool.FreeTickets + purchased);
        }
    }

    public static int SubtractTicket(User user, int eventId, int count)
    {
        lock (user)
        {
            var charge = ResolveCharge(eventId) ?? throw new InvalidOperationException("Missing event ticket configuration.");
            var items = GetPurchasedTickets(user, charge.ItemId).ToList();
            int purchased = items.Sum(item => item.Count);
            var pool = GetPool(user, charge, purchased);
            int available = checked(pool.FreeTickets + purchased);
            if (count <= 0 || count > available)
                throw new InvalidOperationException("Insufficient event tickets.");

            int free = Math.Min(count, pool.FreeTickets);
            int paid = count - free;
            foreach (var item in items)
            {
                if (paid == 0)
                    break;
                int spent = Math.Min(item.Count, paid);
                user.RemoveItemBySerialNumber(item.Isn, spent);
                paid -= spent;
            }
            pool.FreeTickets -= free;
            return available - count;
        }
    }

    private static EventStoryTicketData GetPool(User user, AutoChargeRecord charge, int purchased)
    {
        int day = user.GetDateDay();
        int maximum = Math.Max(0, charge.AutoChargeMax);
        if (!user.EventStoryTickets.TryGetValue(charge.ItemId, out var pool))
        {
            var data = GameData.Instance;
            // Only rows with a valid charge could have actually spent free tickets in the old code.
            var oldBalances = data.EventStoryTable.Values
                .Where(story => data.AutoChargeTable.TryGetValue(story.AutoChargeId, out var oldCharge) &&
                    oldCharge.ItemId == charge.ItemId && oldCharge.AutoChargeMax > 0)
                .GroupBy(story => story.EventId)
                .Select(group => new { EventId = group.Key, Charge = data.AutoChargeTable[group.First().AutoChargeId] })
                .Where(entry => user.EventInfo.TryGetValue(entry.EventId, out var state) && state.LastDay == day)
                .ToList();
            int free = oldBalances.Count == 0 ? Math.Max(0, maximum - purchased) : maximum;
            foreach (var entry in oldBalances)
            {
                int oldMax = entry.Charge.AutoChargeMax;
                int spent = oldMax - Math.Clamp(user.EventInfo[entry.EventId].FreeTicket, 0, oldMax);
                free = Math.Max(0, free - spent);
            }
            pool = new EventStoryTicketData { LastDay = day, FreeTickets = free };
            user.EventStoryTickets.Add(charge.ItemId, pool);
        }
        else if (pool.LastDay != day)
        {
            pool.LastDay = day;
            // Refill up to the cap. Purchased tickets already count toward it.
            pool.FreeTickets = Math.Max(Math.Clamp(pool.FreeTickets, 0, maximum), maximum - purchased);
        }
        return pool;
    }

    private static IEnumerable<DbItemData> GetPurchasedTickets(User user, int itemId) =>
        user.Items.Where(item => item.ItemType == itemId && item.Count > 0);

    private static AutoChargeRecord? ResolveCharge(int eventId)
    {
        var data = GameData.Instance;
        var stories = data.EventStoryTable.Values.Where(story => story.EventId == eventId).ToList();
        var direct = stories.Select(story => data.AutoChargeTable.GetValueOrDefault(story.AutoChargeId))
            .FirstOrDefault(charge => charge is { ItemId: > 0 });
        if (direct != null)
            return direct;

        if (stories.Count == 0 || !data.eventManagers.TryGetValue(eventId, out var selected))
            return null;

        // A story part may inherit its ticket from another story under the same event banner.
        int parentId = selected.ParentsEventId > 0 ? selected.ParentsEventId :
            selected.SetField > 0 ? selected.SetField : eventId;
        var family = data.eventManagers.Values.Where(manager => manager.Id == parentId ||
            manager.ParentsEventId == parentId || manager.SetField == parentId).Select(manager => manager.Id).ToHashSet();
        var candidates = data.EventStoryTable.Values.Where(story => family.Contains(story.EventId))
            .Select(story => data.AutoChargeTable.GetValueOrDefault(story.AutoChargeId))
            .OfType<AutoChargeRecord>().Where(charge => charge.ItemId > 0)
            .DistinctBy(charge => charge.ItemId).ToList();

        var dungeonIds = stories.SelectMany(story => new[] { story.DungeonId1, story.DungeonId2 }).ToHashSet();
        var difficultyGroups = data.EventDungeonTable.Values.Where(dungeon => dungeonIds.Contains(dungeon.Id))
            .Select(dungeon => dungeon.DifficultGroup).ToHashSet();
        var stageGroups = data.EventDungeonDifficultTable.Values.Where(difficulty => difficultyGroups.Contains(difficulty.Group))
            .Select(difficulty => difficulty.StageGroup).ToHashSet();
        var ticketIds = data.EventDungeonStageTable.Values.Where(stage => stageGroups.Contains(stage.Group))
            .Select(stage => data.EventDungeonSpotBattleTable.GetValueOrDefault(stage.StageId))
            .Where(battle => battle is { TicketItemCount: > 0, TicketItemId: > 0 })
            .Select(battle => battle!.TicketItemId).ToHashSet();
        var matching = candidates.Where(charge => ticketIds.Contains(charge.ItemId)).ToList();
        if (matching.Count == 0)
            matching = candidates.Where(charge => ticketIds.Contains(charge.Id)).ToList();
        if (matching.Count == 1)
            return matching[0];
        return candidates.Count == 1 &&
            stories.Any(story => story.PartType == StoryEventPartType.TwoPart) ? candidates[0] : null;
    }
}
