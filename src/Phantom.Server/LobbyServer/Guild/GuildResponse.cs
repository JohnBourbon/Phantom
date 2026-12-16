using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Guild;

internal static class GuildResponse
{
    public static NetGuildData CreateDetails(GuildDetails guild) => new()
    {
        Gsn = guild.Number,
        Name = guild.Guild.Name,
        Emblem = guild.Emblem,
        Locale = guild.Locale,
        Notice = guild.Notice,
        Desc = guild.Description,
        JoinLevel = guild.JoinLevel,
        JoinType = (int)guild.Guild.Admission,
        Grade = guild.Grade,
        Exp = guild.Experience,
        ActivityPoint = guild.ActivityTotal,
        ActivityPointDaily = guild.ActivityDaily,
        ActivityPointRecent = guild.ActivityRecent,
        UnionRaidTier = (int)RaidTier(guild.Number).RankType,
        UnionRaidTierNumber = RaidTier(guild.Number).TierNumber
    };

    public static NetSimpleGuildData CreateSummary(GuildDetails guild) => new()
    {
        Gsn = guild.Number,
        Name = guild.Guild.Name,
        Emblem = guild.Emblem,
        Grade = guild.Grade,
        MemberCount = guild.Guild.MemberCount,
        ActivityPoint = guild.ActivityTotal,
        ActivityPointDaily = guild.ActivityDaily,
        ActivityPointRecent = guild.ActivityRecent,
        UnionRaidTier = (int)DefaultRaidTier.RankType,
        UnionRaidTierNumber = DefaultRaidTier.TierNumber
    };

    // The tier the union reached last Union Raid season, or the lowest one before its first season.
    private static Data.UnionRaidRankingTierRecord RaidTier(long number) =>
        JsonDb.Instance.UnionRaidTiers.TryGetValue((int)number, out var id) &&
        Data.GameData.Instance?.UnionRaidRankingTierTable.GetValueOrDefault(id) is { } tier ? tier : DefaultRaidTier;

    private static Data.UnionRaidRankingTierRecord DefaultRaidTier =>
        Data.GameData.Instance?.UnionRaidRankingTierTable.Values
            .OrderByDescending(tier => tier.RankType).ThenBy(tier => tier.TierNumber).FirstOrDefault()
        ?? new() { RankType = Data.UnionRaidRankingTier.Beginner, TierNumber = 1 };

    public static IEnumerable<NetGuildMemberData> CreateMembers(GameContext context, GuildDetails guild)
    {
        foreach (var member in guild.Members)
        {
            var player = JsonDb.GetUser(member.UserId);
            var account = context.Users.Find(member.UserId);
            if (player is null || account is null || member.UserId > long.MaxValue)
                continue;

            yield return new NetGuildMemberData
            {
                Usn = (long)member.UserId,
                Type = (int)member.Role,
                JoinedAt = member.JoinedAt.UtcTicks,
                Nickname = account.Nickname,
                Lv = player.userPointData.UserLevel,
                TeamCombat = NetUtils.GetDisplayedTeam(player).TeamCombat,
                ActivityPointDaily = member.ActivityDaily,
                ActivityPointRecent = member.ActivityRecent,
                Server = 1001,
                Icon = player.ProfileIconId,
                IconPrism = player.ProfileIconIsPrism,
                Frame = player.ProfileFrame,
                UserTitleId = player.TitleId,
                SendMailAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(member.MailSentAt ?? DateTime.UnixEpoch),
                LastActionAt = player.LastLogin.Ticks
            };
        }
    }
}
