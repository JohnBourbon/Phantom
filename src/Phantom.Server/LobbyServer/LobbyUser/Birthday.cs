using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/user/birthday/get")]
public class GetBirthday : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetBirthday>();
        var user = GetUser();
        NetUserBirthdayData? birthday;
        lock (user)
            birthday = Birthday.CreateResponse(user.BirthdayMonth, user.BirthdayDay, DateTime.UtcNow);

        await WriteDataAsync(new ResGetBirthday { Birthday = birthday });
    }
}

[GameRequest("/user/birthday/set")]
public class SetBirthday : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetBirthday>();
        var user = GetUser();
        NetUserBirthdayData? birthday;

        lock (user)
        {
            if (Birthday.IsValid(request.Month, request.Day) &&
                (request.Month != user.BirthdayMonth || request.Day != user.BirthdayDay))
            {
                user.BirthdayMonth = request.Month;
                user.BirthdayDay = request.Day;
                JsonDb.Save();
            }

            birthday = Birthday.CreateResponse(user.BirthdayMonth, user.BirthdayDay, DateTime.UtcNow);
        }

        await WriteDataAsync(new ResSetBirthday { Birthday = birthday });
    }
}

internal static class Birthday
{
    internal static bool IsValid(int month, int day) =>
        month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2000, month);

    internal static NetUserBirthdayData? CreateResponse(int month, int day, DateTime utcNow)
    {
        // A present birthday message puts the client in edit mode.
        // Omit it until the player has saved a valid date.
        if (!IsValid(month, day))
            return null;

        var data = new NetUserBirthdayData
        {
            Month = month,
            Day = day,
            ChangeableAt = new Timestamp()
        };

        // Keep today's birthday active throughout the UTC calendar day.
        for (int year = utcNow.Year; ; year++)
        {
            if (day > DateTime.DaysInMonth(year, month))
                continue;

            var next = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
            if (next < utcNow.Date)
                continue;

            data.NextBirthdayAt = Timestamp.FromDateTime(next);
            return data;
        }
    }
}
