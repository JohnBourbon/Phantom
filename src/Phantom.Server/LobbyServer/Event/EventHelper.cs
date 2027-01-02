using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Gacha;
using Phantom.Server.Utils;
using log4net;
using Newtonsoft.Json;

namespace Phantom.Server.LobbyServer.Event;

public class EventHelper
{
    private static readonly ILog log = LogManager.GetLogger(typeof(EventHelper));

    internal static HashSet<int> GetEventFamilyIds(GameData data, int eventId)
    {
        var roots = new HashSet<int> { eventId };
        if (data.eventManagers.TryGetValue(eventId, out var selected))
        {
            if (selected.ParentsEventId > 0) roots.Add(selected.ParentsEventId);
            if (selected.SetField > 0) roots.Add(selected.SetField);
        }

        var family = new HashSet<int>(roots);
        foreach (var manager in data.eventManagers.Values)
            if (roots.Contains(manager.ParentsEventId) || roots.Contains(manager.SetField))
                family.Add(manager.Id);
        return family;
    }

    public static void AddEvents(User user, ref ResGetEventList response)
    {
        if (NewYearGuaranteedRecruit.EventData(DateTime.UtcNow) is { } guaranteedRecruit)
            AddEvents(user, ref response, [guaranteedRecruit]);

        var eventManagers = GameData.Instance.eventManagers.Values.ToList();
        AddEvents(user, ref response, GetCoopEventData(eventManagers));

        List<LobbyPrivateBannerRecord> lobbyPrivateBanners = GetLobbyPrivateBannerData(user);
        if (lobbyPrivateBanners.Count == 0)
        {
            // No active lobby private banners
            Logging.WriteLine("No active lobby private banners found.", LogType.Warning);
            return;
        }

        foreach (var banner in lobbyPrivateBanners)
        {
            // Get all events (including child events) associated with this banner
            List<NetEventData> events = GetEventData(banner, eventManagers);
            log.Debug($"Banner EventId: {banner.EventId} has {events.Count} associated events: {JsonConvert.SerializeObject(events)}");
            AddEvents(user, ref response, events);

            // Additionally, get any gacha events associated with this banner
            List<EventSystemType> systemTypes = [EventSystemType.PickupGachaEvent, EventSystemType.BoxGachaEvent, EventSystemType.LoginEvent];
            List<NetEventData> gachaEvents = GetEventDataBySystemTypes(banner, eventManagers, systemTypes);
            log.Debug($"Banner EventId: {banner.EventId} has {gachaEvents.Count} associated gacha events: {JsonConvert.SerializeObject(gachaEvents)}");
            AddEvents(user, ref response, gachaEvents);

            // add challenge events
            var challengeEvents = GetChallengeEventData(banner, eventManagers);
            log.Debug($"Banner EventId: {banner.EventId} has {challengeEvents.Count} associated challenge events: {JsonConvert.SerializeObject(challengeEvents)}");
            AddEvents(user, ref response, challengeEvents);
        }
        // add daily mission events
        List<NetEventData> dailyMissionEvents = GetDailyMissionEventData(user, eventManagers);
        log.Debug($"Found {dailyMissionEvents.Count} associated daily mission events: {JsonConvert.SerializeObject(dailyMissionEvents)}");
        AddEvents(user, ref response, dailyMissionEvents);
        if (RaidRushNavigation.EventData() is { } raidRush)
            AddEvents(user, ref response, [raidRush]);
    }

    public static void AddJoinedEvents(User user, ref ResGetJoinedEvent response)
    {
        if (NewYearGuaranteedRecruit.EventData(DateTime.UtcNow) is { } guaranteedRecruit)
            AddJoinedEvents(user, ref response, [guaranteedRecruit]);

        var eventManagers = GameData.Instance.eventManagers.Values.ToList();
        AddJoinedEvents(user, ref response, GetCoopEventData(eventManagers), useStartAsJoinDate: true);

        List<LobbyPrivateBannerRecord> lobbyPrivateBanners = GetLobbyPrivateBannerData(user);
        if (lobbyPrivateBanners.Count == 0)
        {
            // No active lobby private banners
            Logging.WriteLine("No active lobby private banners found.", LogType.Warning);
            return;
        }

        foreach (var banner in lobbyPrivateBanners)
        {

            // Get all events (including child events) associated with this banner
            var events = GetEventData(banner, eventManagers);
            log.Debug($"Banner EventId: {banner.EventId} has {events.Count} associated events: {JsonConvert.SerializeObject(events)}");
            AddJoinedEvents(user, ref response, events);

            // add gacha events
            List<EventSystemType> systemTypes = [EventSystemType.PickupGachaEvent, EventSystemType.BoxGachaEvent, EventSystemType.LoginEvent];
            List<NetEventData> gachaEvents = GetEventDataBySystemTypes(banner, eventManagers, systemTypes);
            log.Debug($"Banner EventId: {banner.EventId} has {gachaEvents.Count} associated gacha events: {JsonConvert.SerializeObject(gachaEvents)}");
            AddJoinedEvents(user, ref response, gachaEvents);

            // add challenge events
            List<NetEventData> challengeEvents = GetChallengeEventData(banner, eventManagers);
            log.Debug($"Banner EventId: {banner.EventId} has {challengeEvents.Count} associated challenge events: {JsonConvert.SerializeObject(challengeEvents)}");
            AddJoinedEvents(user, ref response, challengeEvents);
        }
        // add daily mission events
        List<NetEventData> dailyMissionEvents = GetDailyMissionEventData(user, eventManagers);
        log.Debug($"Found {dailyMissionEvents.Count} associated daily mission events: {JsonConvert.SerializeObject(dailyMissionEvents)}");
        AddJoinedEvents(user, ref response, dailyMissionEvents, useStartAsJoinDate: true);
        if (RaidRushNavigation.EventData() is { } raidRush)
            AddJoinedEvents(user, ref response, [raidRush]);
    }

    /// <summary>
    /// The standalone co-op event (EventSystemType.CooperationEvent without a parent event). The official
    /// server rotates them; Phantom keeps the newest one open.
    /// </summary>
    public static IEnumerable<EventManagerRecord> CoopEvents(IEnumerable<EventManagerRecord> eventManagers) =>
        eventManagers.Where(em => em.EventSystemType == EventSystemType.CooperationEvent && em.ParentsEventId == 0 && em.Id < 100000);

    public static EventManagerRecord? GetCurrentCoopEvent(IEnumerable<EventManagerRecord> eventManagers)
    {
        var all = CoopEvents(eventManagers).ToList();
        int chosen = JsonDb.Instance?.CoopEventId ?? 0;
        return all.FirstOrDefault(em => em.Id == chosen) ?? all.OrderByDescending(em => em.Id).FirstOrDefault();
    }

    private static List<NetEventData> GetCoopEventData(List<EventManagerRecord> eventManagers)
    {
        var coop = GetCurrentCoopEvent(eventManagers);
        if (coop == null) return [];
        // Start the event (day - 1) days ago so the game shows the chosen day and its daily rules.
        int day = Math.Max(1, JsonDb.Instance?.CoopEventDay ?? 1);
        var now = DateTime.UtcNow;
        var start = now.Date.AddDays(-(day - 1));
        var end = User.GetWeeklyMissionResetTime(now).AddDays(7);
        return [new NetEventData
        {
            Id = coop.Id,
            EventSystemType = (int)coop.EventSystemType,
            EventStartDate = start.Ticks,
            EventVisibleDate = start.Ticks,
            EventEndDate = end.Ticks,
            EventDisableDate = end.Ticks,
        }];
    }

    private static List<NetEventData> GetEventData(LobbyPrivateBannerRecord banner, List<EventManagerRecord> eventManagers)
    {
        List<NetEventData> events = [];

        if (!eventManagers.Any(em => em.Id == banner.EventId))
        {
            Logging.WriteLine($"No event manager found for Banner EventId: {banner.EventId}", LogType.Warning);
            return events;
        }
        // Add the main event associated with the banner
        var mainEvent = eventManagers.First(em => em.Id == banner.EventId);
        events.Add(new NetEventData()
        {
            Id = mainEvent.Id,
            EventSystemType = (int)mainEvent.EventSystemType,
            // EventStartDate = banner.StartDate.Ticks,
            // EventVisibleDate = banner.StartDate.Ticks,
            // EventDisableDate = banner.EndDate.Ticks,
            // EventEndDate = banner.EndDate.Ticks
        });
        // Add child events associated with the main event
        var childEvents = eventManagers.Where(em => em.ParentsEventId == banner.EventId || em.SetField == banner.EventId).ToList();
        foreach (var childEvent in childEvents)
        {
            events.Add(new NetEventData()
            {
                Id = childEvent.Id,
                EventSystemType = (int)childEvent.EventSystemType,
                // EventStartDate = banner.StartDate.Ticks,
                // EventVisibleDate = banner.StartDate.Ticks,
                // EventDisableDate = banner.EndDate.Ticks,
                // EventEndDate = banner.EndDate.Ticks
            });
        }
        return events;
    }

    private static List<NetEventData> GetEventDataBySystemTypes(LobbyPrivateBannerRecord banner, List<EventManagerRecord> eventManagers, List<EventSystemType> systemTypes)
    {
        List<NetEventData> events = [];
        // Find all event banner resource tables associated with this banner's EventId
        List<string> eventBannerResourceTables = [.. eventManagers.Where(em =>
            (em.SetField == banner.EventId || em.ParentsEventId == banner.EventId)
            && em.EventBannerResourceTable.StartsWith("event_")).Select(em => em.EventBannerResourceTable)];
        eventBannerResourceTables = [.. eventBannerResourceTables.Distinct()];
        log.Debug($"Banner EventId: {banner.EventId} has {eventBannerResourceTables.Count} associated event banner resource tables: {JsonConvert.SerializeObject(eventBannerResourceTables)}");
        if (eventBannerResourceTables.Count == 0)
        {
            Logging.WriteLine($"No associated event banner resource tables found for Banner EventId: {banner.EventId}", LogType.Warning);
            return events;
        }

        // Find all events matching the banner resource tables and specified system types
        var gachaEvents = eventManagers.Where(em =>
        eventBannerResourceTables.Contains(em.EventBannerResourceTable)
        && systemTypes.Contains(em.EventSystemType)).ToList();
        log.Debug($"Found {gachaEvents.Count} gacha events from banner resource tables: {JsonConvert.SerializeObject(gachaEvents)}");
        if (gachaEvents.Count == 0)
        {
            Logging.WriteLine($"No gacha events found for Banner EventId: {banner.EventId}", LogType.Warning);
            return events;
        }

        // Add each gacha event to the list
        foreach (var gachaEvent in gachaEvents)
        {
            events.Add(new NetEventData()
            {
                Id = gachaEvent.Id,
                EventSystemType = (int)gachaEvent.EventSystemType,
                // EventStartDate = banner.StartDate.Ticks,
                // EventVisibleDate = banner.StartDate.Ticks,
                // EventDisableDate = banner.EndDate.Ticks,
                // EventEndDate = banner.EndDate.Ticks
            });

            // We also need to check if there is a step payback event attached to the gacha
           foreach(var gachaBanner in GameData.Instance.gachaTypes.Where(g => g.Value.EventId == gachaEvent.Id))
            {
                // We have the gacha, now check for a payback table
                foreach(var payback in GameData.Instance.GachaPaybackRecords.Where( p => p.Value.GachaId == gachaBanner.Value.Id)){

                    // Get the type from the evevent manager table
                    if (GameData.Instance.eventManagers.ContainsKey(payback.Value.EventId)){

                        var ev = GameData.Instance.eventManagers[payback.Value.EventId];

                        events.Add(new NetEventData()
                        {
                            Id = ev.Id,
                            EventSystemType = (int) ev.EventSystemType
                        });
                    }
                }
            }
        }
        return events;
    }

    private static List<NetEventData> GetChallengeEventData(LobbyPrivateBannerRecord banner, List<EventManagerRecord> eventManagers)
    {
        List<NetEventData> events = [];

        // Find all challenge events (ChallengeModeEvent) associated with this banner's EventId
        var challengeEvents = eventManagers.Where(em =>
        em.ParentsEventId == banner.EventId && em.EventSystemType == EventSystemType.ChallengeModeEvent).ToList();
        log.Debug($"Found {challengeEvents.Count} challenge events from banner resource tables: {JsonConvert.SerializeObject(challengeEvents)}");
        if (challengeEvents.Count == 0)
        {
            Logging.WriteLine($"No challenge events found for Banner EventId: {banner.EventId}", LogType.Warning);
            return events;
        }

        // Add each challenge event to the list
        foreach (var challengeEvent in challengeEvents)
        {
            events.Add(new NetEventData()
            {
                Id = challengeEvent.Id,
                EventSystemType = (int)challengeEvent.EventSystemType,
                // EventStartDate = banner.StartDate.Ticks,
                // EventVisibleDate = banner.StartDate.Ticks,
                // EventDisableDate = banner.EndDate.Ticks,
                // EventEndDate = banner.EndDate.Ticks
            });
        }
        return events;
    }

    /// <summary>
    /// Get active lobby private banner data
    /// </summary>
    /// <returns>List of active lobby private banners</returns>
    public static List<LobbyPrivateBannerRecord> GetLobbyPrivateBannerData(User user)
    {
        var lobbyPrivateBannerIds = user.LobbyPrivateBannerIds;
        var lobbyPrivateBannerRecords = GameData.Instance.LobbyPrivateBannerTable.Values;
        List<LobbyPrivateBannerRecord> lobbyPrivateBanners = [];

        // Priority 1: user-specific banner IDs
        if (lobbyPrivateBannerIds is not null && lobbyPrivateBannerIds.Count > 0)
        {
            lobbyPrivateBanners = [.. lobbyPrivateBannerRecords.Where(b => lobbyPrivateBannerIds.Contains(b.Id))];
        }
        // Priority 2: server-wide active event banners (configured via admin panel)
        else if (JsonDb.Instance.ActiveEventBannerIds.Count > 0)
        {
            lobbyPrivateBanners = [.. lobbyPrivateBannerRecords.Where(b => JsonDb.Instance.ActiveEventBannerIds.Contains(b.Id))];
        }
        // Priority 3: fallback to the latest event
        if (lobbyPrivateBanners.Count == 0)
        {
            lobbyPrivateBanners.Add(lobbyPrivateBannerRecords.Last());
        }
        Logging.WriteLine($"Found {lobbyPrivateBanners.Count} active lobby private banners.", LogType.Debug);
        log.Debug($"Active lobby private banners: {JsonConvert.SerializeObject(lobbyPrivateBanners)}");
        return lobbyPrivateBanners;
    }

    internal static long GetStartDate(User user, int eventId)
    {
        lock (user)
        {
            if (!user.EventInfo.TryGetValue(eventId, out var state))
                user.EventInfo[eventId] = state = new EventData();
            if (state.StartedAt == 0)
            {
                // Preserve Phantom's existing initial event age, then keep that date stable.
                state.StartedAt = DateTime.UtcNow.AddDays(-21).Ticks;
                JsonDb.Save();
            }
            return state.StartedAt;
        }
    }

    private static void AddEvents(User user, ref ResGetEventList response, List<NetEventData> eventDatas)
    {
        foreach (var eventData in eventDatas)
        {
            // if (eventData.Id == 70115) continue;
            // Avoid adding duplicate events
            if (!response.EventList.Any(e => e.Id == eventData.Id))
            {
                if (eventData.EventStartDate == 0) eventData.EventStartDate = GetStartDate(user, eventData.Id);
                if (eventData.EventVisibleDate == 0) eventData.EventVisibleDate = eventData.EventStartDate;
                if (eventData.EventDisableDate == 0) eventData.EventDisableDate = EventPeriods.GetEnd(eventData.Id);
                if (eventData.EventEndDate == 0) eventData.EventEndDate = EventPeriods.GetEnd(eventData.Id);

                if (eventData.Id != 10046) // todo fix properly
                    response.EventList.Add(eventData);
            }
            else
            {
                log.Debug($"Skipping duplicate event Id: {eventData.Id}");
            }
        }
    }

    private static void AddJoinedEvents(User user, ref ResGetJoinedEvent response, List<NetEventData> eventDatas,
        bool useStartAsJoinDate = false)
    {
        foreach (var eventData in eventDatas)
        {
            if (eventData.Id == 70115) continue;
            // Avoid adding duplicate events
            if (!response.EventWithJoinData.Any(e => e.EventData.Id == eventData.Id))
            {
                if (eventData.EventStartDate == 0) eventData.EventStartDate = GetStartDate(user, eventData.Id);
                if (eventData.EventVisibleDate == 0) eventData.EventVisibleDate = eventData.EventStartDate;
                if (eventData.EventDisableDate == 0) eventData.EventDisableDate = EventPeriods.GetEnd(eventData.Id);
                if (eventData.EventEndDate == 0) eventData.EventEndDate = EventPeriods.GetEnd(eventData.Id);
                response.EventWithJoinData.Add(new NetEventWithJoinData()
                {

                    EventData = eventData,
                    JoinAt = useStartAsJoinDate ? eventData.EventStartDate : 0
                });
            }
            else
            {
                log.Debug($"Skipping duplicate event Id: {eventData.Id}");
            }
        }
    }

    private static List<NetEventData> GetDailyMissionEventData(User user, List<EventManagerRecord> eventManagers)
    {
        List<NetEventData> events = [];

        List<int> dailyEventIds;
        lock (user)
        {
            dailyEventIds = GameData.Instance.DailyMissionEventSettingTable.Values
                .Where(setting => Mission.ObtainDailyMissionReward.HasUnlockedEvent(user, setting))
                .Select(setting => setting.EventId)
                .ToList();
        }
        log.Debug($"Daily Mission Event IDs: {JsonConvert.SerializeObject(dailyEventIds)}");
        var dailyEvents = eventManagers.Where(em => dailyEventIds.Contains(em.Id)).ToList();
        log.Debug($"Found {dailyEvents.Count} daily events: {JsonConvert.SerializeObject(dailyEvents)}");
        if (dailyEvents.Count == 0)
        {
            Logging.WriteLine("No daily events found.", LogType.Warning);
            return events;
        }

        // Keep the event available while retaining the player's original join date.
        var end = DateTime.UtcNow.AddDays(30);
        foreach (var dailyEvent in dailyEvents)
        {
            var start = GetDailyMissionEventStart(user, dailyEvent.Id);
            events.Add(new NetEventData()
            {
                Id = dailyEvent.Id,
                EventSystemType = (int)dailyEvent.EventSystemType,
                EventStartDate = start.Ticks,
                EventVisibleDate = start.Ticks,
                EventDisableDate = end.Ticks,
                EventEndDate = end.Ticks
            });
        }
        return events;
    }

    internal static DateTime GetDailyMissionEventStart(User user, int eventId)
    {
        lock (user)
        {
            if (!user.EventMissionInfo.TryGetValue(eventId, out var state))
            {
                state = new EventMissionData();
                user.EventMissionInfo.Add(eventId, state);
            }

            if (state.DailyEventJoinedAt == 0)
            {
                // Older saves only have the latest claim time. Keep the event
                // start before that time so existing claim records stay valid.
                var reference = state.LastDate > 0
                    ? new DateTime(state.LastDate, DateTimeKind.Utc)
                    : DateTime.UtcNow;
                int resetHour = JsonDb.Instance.ResetHourUtcTime;
                var start = reference.AddHours(-resetHour).Date.AddHours(resetHour);
                state.DailyEventJoinedAt = start.Ticks;
                JsonDb.Save();
            }

            return new DateTime(state.DailyEventJoinedAt, DateTimeKind.Utc);
        }
    }

}
