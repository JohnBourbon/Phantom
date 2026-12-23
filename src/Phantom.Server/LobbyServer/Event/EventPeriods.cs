using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event;

/// <summary>
/// Closing dates of banners and events. The game data does not include them (the official server sends
/// them), so each event lasts three weeks from the first time it is open here. The remaining days go
/// down every day and, at the end, an event that is still selected opens for another three weeks.
/// </summary>
internal static class EventPeriods
{
    private const int Days = 21;

    public static long GetEnd(int eventId)
    {
        var db = JsonDb.Instance;
        DateTime now = DateTime.UtcNow;
        lock (db.EventPeriodStarts)
        {
            bool known = db.EventPeriodStarts.TryGetValue(eventId, out long ticks);
            DateTime start = Current(known ? new DateTime(ticks, DateTimeKind.Utc) : null, now, db.ResetHourUtcTime);
            if (!known || start.Ticks != ticks)
            {
                db.EventPeriodStarts[eventId] = start.Ticks;
                JsonDb.Save();
            }
            return start.AddDays(Days).Ticks;
        }
    }

    /// <summary>Starts the count again, after the open events are changed in GM Tools.</summary>
    public static void Restart()
    {
        var starts = JsonDb.Instance.EventPeriodStarts;
        lock (starts) starts.Clear();
    }

    internal static DateTime Current(DateTime? start, DateTime now, int resetHour)
    {
        if (start is not { } from || from > now) return now.AddHours(-resetHour).Date.AddHours(resetHour);
        int periods = (int)((now - from).TotalDays / Days);
        return from.AddDays(periods * Days);
    }
}
