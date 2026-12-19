using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Intercept;

[GameRequest("/intercept/getclearinfo")]
public class GetInterceptClearInfo : LobbyMessage
{
    private enum Tab { Recommended = 0, Friends = 1, Union = 2 }
    private enum Period { Month = 0, Week = 1, Day = 2, All = 3 }
    private enum Order { Stage = 0, Combat = 1, Recent = 2 }

    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetInterceptClearInfo>();
        var viewer = GetUser();
        await WriteDataAsync(GetHistories(viewer, request));
    }

    private ResGetInterceptClearInfo GetHistories(User viewer, ReqGetInterceptClearInfo request)
    {
        var response = new ResGetInterceptClearInfo();
        var tab = (Tab)request.TabType;
        if (!Enum.IsDefined(tab) || request.Intercept is < 0 or > 2 || request.InterceptId <= 0)
            return response;

        var friends = JsonDb.Instance.Friends.Copy();
        var blocked = friends.Blocks.Where(block => block.Owner == viewer.ID || block.Target == viewer.ID)
            .Select(block => block.Owner == viewer.ID ? block.Target : block.Owner).ToHashSet();
        var guildNames = GuildService.MemberNames();
        HashSet<ulong>? included = tab switch
        {
            Tab.Friends => friends.Relationships
                .Where(relationship => relationship.AcceptedAt.HasValue && relationship.Includes(viewer.ID))
                .Select(relationship => relationship.Other(viewer.ID)).ToHashSet(),
            Tab.Union => GuildService.FindMembership(viewer.ID)?.Members.Select(member => member.UserId).ToHashSet() ?? [],
            _ => null
        };
        var names = GameContext.Users.Select(account => new { account.ID, account.Nickname })
            .ToDictionary(account => account.ID, account => account.Nickname);
        DateTime now = DateTime.UtcNow;
        long since = (Period)request.FilterType switch
        {
            Period.Week => now.AddDays(-7).Ticks,
            Period.Day => now.AddDays(-1).Ticks,
            Period.All => 0,
            _ => now.AddMonths(-1).Ticks
        };

        var entries = new List<NetInterceptClearInfo>();
        foreach (var player in JsonDb.Instance.Users.ToArray())
        {
            if (player.ID > long.MaxValue || !names.TryGetValue(player.ID, out var name) ||
                blocked.Contains(player.ID) || (included is not null && !included.Contains(player.ID)))
                continue;

            lock (player)
            {
                var history = player.InterceptionHistory.Where(entry => entry.Type == request.Intercept &&
                    entry.BossId == request.InterceptId && entry.ClearedAt >= since);
                foreach (var entry in history)
                    entries.Add(ToNetEntry(player, name ?? "", guildNames.GetValueOrDefault(player.ID) ?? "", entry));
            }
        }

        var ordered = (Order)request.OrderType switch
        {
            Order.Combat => entries.OrderBy(entry => entry.TeamCombat == 0 ? int.MaxValue : entry.TeamCombat)
                .ThenByDescending(entry => entry.Step).ThenByDescending(entry => entry.Damage),
            Order.Recent => entries.OrderByDescending(entry => entry.ClearedAt),
            _ => entries.OrderByDescending(entry => entry.Step).ThenByDescending(entry => entry.Damage)
        };
        response.Histories.AddRange(ordered.ThenByDescending(entry => entry.ClearedAt)
            .ThenBy(entry => entry.User.Usn).Take(50));
        return response;
    }

    private static NetInterceptClearInfo ToNetEntry(User player, string name, string guild,
        InterceptionClearHistory entry)
    {
        int combat = (int)Math.Clamp(entry.Slots.Sum(slot => (long)slot.Combat), 0, int.MaxValue);
        var result = new NetInterceptClearInfo
        {
            User = new NetWholeUserData
            {
                Usn = (long)player.ID,
                Nickname = name,
                GuildName = guild,
                Lv = player.userPointData.UserLevel,
                Frame = player.ProfileFrame,
                Icon = player.ProfileIconId,
                IconPrism = player.ProfileIconIsPrism,
                UserTitleId = player.TitleId,
                TeamCombat = combat,
                LastActionAt = player.LastLogin.Ticks,
                Server = 1001
            },
            TeamCombat = combat,
            Damage = entry.Damage,
            Step = entry.Step,
            ClearedAt = entry.ClearedAt
        };
        result.Slots.AddRange(entry.Slots.Select(slot => new NetInterceptClearInfoTeam
        {
            Slot = slot.Slot,
            Tid = slot.Tid,
            Lv = slot.Level,
            Combat = slot.Combat
        }));
        return result;
    }
}
