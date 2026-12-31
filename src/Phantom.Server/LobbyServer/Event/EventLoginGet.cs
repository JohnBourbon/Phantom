using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/login/get")]
public class EventLoginGet : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqLoginEventData>();
        var user = GetUser();
        var stamps = LoginStamps.GetDays(req.EventId);
        bool raidRush = req.EventId == RaidRushNavigation.LoginEventId;
        long endDate = raidRush ? RaidRushNavigation.LoginEnd.Ticks : EventPeriods.GetEnd(req.EventId);
        var response = new ResLoginEventData
        {
            EndDate = endDate,
            DisableDate = endDate,
            LastAttendance = new LoginEventAttendance()
        };

        if (stamps.Length > 0)
        {
            lock (user)
            {
                var now = DateTime.UtcNow;
                var (state, changed) = !raidRush || RaidRushNavigation.LoginIsOpen(now)
                    ? LoginStamps.UpdateAttendance(user, req.EventId, stamps, now)
                    : (user.LoginEventInfo.GetValueOrDefault(req.EventId), false);
                if (state != null)
                {
                    response.LastAttendance.Day = LoginStamps.GetAvailableDay(user, state, stamps);
                    response.LastAttendance.AttendanceDate = state.LastDate;
                }

                foreach (var stamp in stamps)
                {
                    response.RewardHistories.Add(new LoginEventRewardHistory
                    {
                        Day = stamp.Key,
                        IsReceived = state?.Days.Contains(stamp.Key) == true
                    });
                }

                if (changed)
                    JsonDb.Save();
            }
        }

        await WriteDataAsync(response);
    }
}
