using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Event.StoryEvent;

public static class EventStoryHelper
{
    public static int GetTicket(User user, int eventId)
    {
        lock (user)
        {
            var (items, maximum) = GetItemTicket(user, eventId);
            if (!user.EventInfo.TryGetValue(eventId, out var state))
            {
                state = new EventData { LastDay = user.GetDateDay(), FreeTicket = maximum };
                user.EventInfo.Add(eventId, state);
            }
            if (state.LastDay != user.GetDateDay())
            {
                state.LastDay = user.GetDateDay();
                state.FreeTicket = maximum;
            }
            EventHelper.GetStartDate(user, eventId);
            state.FreeTicket = Math.Clamp(state.FreeTicket, 0, maximum);
            return checked(state.FreeTicket + items.Sum(item => item.Count));
        }
    }

    public static int SubtractTicket(User user, int eventId, int count)
    {
        lock (user)
        {
            int available = GetTicket(user, eventId);
            if (count <= 0 || count > available)
                throw new InvalidOperationException("Insufficient event tickets.");
            var state = user.EventInfo[eventId];
            var (items, _) = GetItemTicket(user, eventId);
            int free = Math.Min(count, state.FreeTicket);
            int paid = count - free;
            foreach (var item in items)
            {
                if (paid == 0)
                    break;
                int spent = Math.Min(item.Count, paid);
                user.RemoveItemBySerialNumber(item.Isn, spent);
                paid -= spent;
            }
            state.FreeTicket -= free;
            return available - count;
        }
    }

    private static (List<DbItemData> Items, int Maximum) GetItemTicket(User user, int eventId)
    {
        var story = GameData.Instance.EventStoryTable.Values.FirstOrDefault(x => x.EventId == eventId);
        if (story == null || !GameData.Instance.AutoChargeTable.TryGetValue(story.AutoChargeId, out var charge))
            return ([], 0);
        return (user.Items.Where(x => x.ItemType == charge.ItemId && x.Count > 0).ToList(),
            Math.Max(0, charge.AutoChargeMax));
    }
}
