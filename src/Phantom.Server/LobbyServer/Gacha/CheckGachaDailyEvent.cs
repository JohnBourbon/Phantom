using Phantom.Server.Data;
using Phantom.Server.Utils;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Phantom.Server.LobbyServer.Gacha;

[GameRequest("/gacha/event/check")]
public class CheckGachaDailyEvent : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqCheckDailyFreeGacha req = await ReadData<ReqCheckDailyFreeGacha>();
               

        ResCheckDailyFreeGacha response = new ResCheckDailyFreeGacha();

        var user = GetUser();

        try
        {
            var evntFree = GameData.Instance.eventManagers[GameData.Instance.gachaTypes[req.GachaId].DailyFreeGachaEventId];

            response.FreeCount = user.GachaDailyFreePulls.Contains(evntFree.Id) ? 0 : 1 ;
            response.EventData = new NetEventData()
            {
                Id = evntFree.Id,
                EventSystemType = (int)evntFree.EventSystemType,
                EventVisibleDate = DateTime.UtcNow.Subtract(TimeSpan.FromDays(7)).Ticks,
                EventStartDate = DateTime.UtcNow.Subtract(TimeSpan.FromDays(1)).Ticks,
                EventEndDate = Event.EventPeriods.GetEnd(evntFree.Id),
                EventDisableDate = Event.EventPeriods.GetEnd(evntFree.Id)
            };
        }
        catch (Exception ex)
        {
            Logging.WriteLine("[CheckGachaDailyEvent] Event was not found in the database.");
        }

        await WriteDataAsync(response);
    }
}
