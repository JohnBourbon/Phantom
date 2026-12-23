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
        long endDate = EventPeriods.GetEnd(req.EventId);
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
                var (state, changed) = LoginStamps.UpdateAttendance(user, req.EventId, stamps, DateTime.UtcNow);
                response.LastAttendance.Day = LoginStamps.GetAvailableDay(user, state, stamps);
                response.LastAttendance.AttendanceDate = state.LastDate;

                foreach (var stamp in stamps)
                {
                    response.RewardHistories.Add(new LoginEventRewardHistory
                    {
                        Day = stamp.Key,
                        IsReceived = state.Days.Contains(stamp.Key)
                    });
                }

                if (changed)
                    JsonDb.Save();
            }
        }

        await WriteDataAsync(response);
    }
}
