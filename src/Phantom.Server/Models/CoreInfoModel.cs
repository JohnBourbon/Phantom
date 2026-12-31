using Phantom.Server.Utils;

namespace Phantom.Server.Models;

/// <summary>
/// NOTE: OBSOLETE: Add new entries to GameContext
/// </summary>
public class CoreInfo
{
    // TODO: Move to GameContext
    public List<User> Users { get; set; } = [];
    public RankData RankDatas { get; set; } = new();
    public FriendState Friends { get; set; } = new();
    /// <summary>Co-op (Cooperation Event) chosen in GM Tools; 0 = the newest one.</summary>
    public int CoopEventId { get; set; }
    /// <summary>Which day of the co-op event is running (its daily rules change by day).</summary>
    public int CoopEventDay { get; set; } = 1;
    /// <summary>Solo Raid season chosen in GM Tools (SoloRaidManagerTable id); 0 = the newest one.</summary>
    public int SoloRaidId { get; set; }
    /// <summary>True when Solo Raid is closed from GM Tools.</summary>
    public bool SoloRaidClosed { get; set; }
    // Union Raid progress per union, keyed by union number.
    public Dictionary<int, Phantom.Server.Services.UnionRaidGuildState> UnionRaids { get; set; } = [];
    // Last season tier of each union (UnionRaidRankingTierTable id), keyed by union number.
    public Dictionary<int, int> UnionRaidTiers { get; set; } = [];
    public System.Collections.Concurrent.ConcurrentDictionary<int, System.Collections.Concurrent.ConcurrentDictionary<long, int>>
        RaidRushRankingPresets { get; set; } = new();
    // Boss HP the client reported while practicing, keyed by UnionRaidPresetTable id.
    public Dictionary<int, long> UnionRaidBossHp { get; set; } = [];

    // General configuration will stay here
    public byte[] LauncherTokenKey { get; set; } = [];
    public int DbVersion { get; set; } = 5;
    public byte[] EncryptionTokenKey { get; set; } = [];
    public LogType LogLevel { get; set; } = LogType.Debug;

    public int MaxInterceptionCount { get; set; } = 3;
    public int DailyArenaExchangeVouchers { get; set; } = 12500;
    public int ArenaSeasonExchangeVouchers { get; set; } = 15250;
    public int ResetHourUtcTime { get; set; } = 20;

    /// <summary>
    /// Globally active event banner IDs. If empty, falls back to user-specific banners or latest event.
    /// </summary>
    public List<int> ActiveEventBannerIds { get; set; } = [];
    /// <summary>When the current period of each open event began (UTC ticks), keyed by event id.</summary>
    public Dictionary<int, long> EventPeriodStarts { get; set; } = [];
}
