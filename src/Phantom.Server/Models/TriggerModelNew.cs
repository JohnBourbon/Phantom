using System.ComponentModel.DataAnnotations.Schema;
using Phantom.Server.Data;

namespace Phantom.Server.Models;
public class TriggerModelNew
{
    // Distinguish actual dated pulls from the legacy lifetime progress imported for Alice Diary.
    internal const Trigger RecordedRecruitment = (Trigger)(-20001);
    // Reserve a value outside the negated event and mission IDs used by other credits.
    internal const Trigger MissionPassSocialPointCredit = (Trigger)(-1_000_000_020);
    internal const Trigger DayByDaySocialPointCredit = (Trigger)(-1_000_020_001);

    // Keep the existing database format, but expose UTC on the wire.
    private static readonly long StoredTimeOffset = TimeSpan.FromHours(9).Ticks;

    internal static long GetStoredTimestamp(DateTime utcTime) => utcTime.Ticks + StoredTimeOffset;

    public Trigger Type { get; set; }
    public long Id { get; set; }
    public long CreatedAt { get; set; }
    public int ConditionId { get; set; }
    public int Value { get; set; }

    [ForeignKey(nameof(UserId))]
    public GameUser User { get; set; }
    public ulong UserId { get; set; }
    
    public NetTrigger ToNet()
    {
        return new()
        {
            ConditionId = ConditionId,
            CreatedAt = CreatedAt > StoredTimeOffset ? CreatedAt - StoredTimeOffset : CreatedAt,
            Seq = Id,
            Trigger = (int)Type,
            UserValue = Value
        };
    }
}
