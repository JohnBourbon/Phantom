using log4net;
using Phantom.Server.Data;
using Phantom.Server.Utils;
using Phantom.Server.Database;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.PartyMatch;

[GameRequest("/partymatch/listinvitation")]
public class ListPartyMatchInvitations : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqListInvitation>();
        User user = GetUser();
        ResListInvitation response = new();
        foreach (var inv in PartyManager.InvitationsFor(user.ID))
        {
            response.InvitationList.Add(new NetInvitation
            {
                FromUser = LobbyHandler.CreateWholeUserDataFromDbUser(inv.From),
                InviteTime = inv.At.Ticks,
                PartyId = inv.PartyId,
                EventId = inv.EventId,
            });
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/partymatch/createparty")]
public class CreateParty : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqCreateParty req = await ReadData<ReqCreateParty>();
        User user = GetUser();
        var party = PartyManager.Create(user.ID, req.EventId);
        await WriteDataAsync(new ResCreateParty
        {
            Code = party.Code,
            PartyAssignment = PartyManager.Assignment(party, ctx),
            Error = CreatePartyError.Success,
        });
    }
}

[GameRequest("/partymatch/joinparty")]
public class JoinParty : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqJoinParty req = await ReadData<ReqJoinParty>();
        User user = GetUser();
        ResJoinParty response = new();
        var party = PartyManager.Get(req.PartyId);
        response.Error = party == null ? JoinPartyError.NotFound : PartyManager.Join(party, user.ID);
        if (party != null && response.Error == JoinPartyError.Success)
        {
            response.PartyAssignment = PartyManager.Assignment(party, ctx);
            response.Code = party.Code;
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/partymatch/joinpartybycode")]
public class JoinPartyByCode : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqJoinPartyByCode req = await ReadData<ReqJoinPartyByCode>();
        User user = GetUser();
        ResJoinPartyByCode response = new();
        var party = PartyManager.GetByCode(req.Code);
        response.Error = party == null ? JoinPartyError.NotFound : PartyManager.Join(party, user.ID, byCode: true);
        if (party != null && response.Error == JoinPartyError.Success)
        {
            response.PartyAssignment = PartyManager.Assignment(party, ctx);
            response.Code = party.Code;
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/partymatch/inviteparty")]
public class InviteParty : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqInviteParty req = await ReadData<ReqInviteParty>();
        User user = GetUser();
        var party = PartyManager.Get(req.PartyId);
        var target = req.ToUsn > 0 ? JsonDb.GetUser((ulong)req.ToUsn) : null;
        var error = party != null && target != null && (req.EventId == 0 || req.EventId == party.EventId) &&
            PartyDiscovery.CanInvite(user.ID, target)
            ? PartyManager.Invite(user.ID, target.ID, party)
            : InvitePartyError.NotInvitable;
        await WriteDataAsync(new ResInviteParty { Error = error });
    }
}

[GameRequest("/partymatch/listfriendparty")]
public class ListFriendParty : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqListFriendParty>();
        var response = new ResListFriendParty();
        response.FriendPartyList.AddRange(PartyDiscovery.For(GetUser().ID, union: false));
        await WriteDataAsync(response);
    }
}

[GameRequest("/partymatch/listguildmemberparty")]
public class ListGuildMemberParty : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqListGuildMemberParty>();
        var response = new ResListGuildMemberParty();
        response.GuildPartyList.AddRange(PartyDiscovery.For(GetUser().ID, union: true));
        await WriteDataAsync(response);
    }
}

[GameRequest("/partymatch/listinvitablefriend")]
public class ListInvitableFriend : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqListInvitableFriend>();
        var response = new ResListInvitableFriend();
        var userId = GetUser().ID;
        response.UserList.AddRange(PartyDiscovery.Invitable(userId, req.EventId, PartyDiscovery.Contacts(userId, union: false)));
        await WriteDataAsync(response);
    }
}

[GameRequest("/partymatch/listinvitableguildmember")]
public class ListInvitableGuildMember : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqListInvitableGuildMember>();
        var response = new ResListInvitableGuildMember();
        var userId = GetUser().ID;
        response.UserList.AddRange(PartyDiscovery.Invitable(userId, req.EventId, PartyDiscovery.Contacts(userId, union: true)));
        await WriteDataAsync(response);
    }
}

[GameRequest("/partymatch/searchuser")]
public class SearchUserForPartyInvite : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSearchUserForInvite>();
        var response = new ResSearchUserForInvite();
        string keyword = req.SearchKeyWord.Trim();
        if (keyword.Length > 0)
        {
            var candidates = ulong.TryParse(keyword, out ulong id)
                ? GameContext.Users.Where(user => user.ID == id)
                : GameContext.Users.Where(user => user.Nickname.ToUpper().Contains(keyword.ToUpperInvariant()));
            response.UserList.AddRange(PartyDiscovery.Invitable(GetUser().ID, req.EventId,
                candidates.OrderBy(user => user.ID).Select(user => user.ID)).Take(30));
        }

        await WriteDataAsync(response);
    }
}

internal static class PartyDiscovery
{
    internal static HashSet<ulong> Contacts(ulong userId, bool union)
    {
        var guild = union ? GuildService.FindMembership(userId) : null;
        return JsonDb.ReadFriends(_ =>
        {
            var friends = JsonDb.Instance.Friends;
            var ids = union
                ? guild?.Members.Select(member => member.UserId).ToHashSet() ?? []
                : friends.Relationships.Where(pair => pair.AcceptedAt.HasValue && pair.Includes(userId))
                    .Select(pair => pair.Other(userId)).ToHashSet();
            ids.Remove(userId);
            ids.ExceptWith(BlockedContacts(userId, friends.Blocks.Select(block => (block.Owner, block.Target))));
            return ids;
        });

    }

    private static IEnumerable<ulong> BlockedContacts(ulong userId, IEnumerable<(ulong Owner, ulong Target)> blocks) =>
        blocks.Where(block => block.Owner == userId || block.Target == userId)
            .Select(block => block.Owner == userId ? block.Target : block.Owner);

    private static HashSet<ulong> BlockedContacts(ulong userId) => JsonDb.ReadFriends(_ =>
        BlockedContacts(userId, JsonDb.Instance.Friends.Blocks.Select(block => (block.Owner, block.Target))).ToHashSet());

    internal static bool CanInvite(ulong userId, User target) =>
        target.ID != userId && !target.IsBanned && !BlockedContacts(userId).Contains(target.ID);

    internal static IEnumerable<NetInvitableUser> Invitable(ulong userId, int eventId, IEnumerable<ulong> candidates)
    {
        var excluded = BlockedContacts(userId);
        excluded.Add(userId);
        var raid = MultiRaidHelper.RaidForEvent(eventId);
        int rewardLimit = raid?.RewardLimitCount is > 0 ? raid.RewardLimitCount : 3;
        foreach (var id in candidates)
        {
            if (excluded.Contains(id) || JsonDb.GetUser(id) is not { IsBanned: false } target) continue;

            int rewardedCount = target.ResetableData.MultiRaidRewardedCount.GetValueOrDefault(eventId);
            yield return new NetInvitableUser
            {
                User = LobbyHandler.CreateWholeUserDataFromDbUser(target),
                RemainRewardCount = Math.Max(0, rewardLimit - rewardedCount)
            };
        }
    }

    internal static IEnumerable<NetAvailableParty> For(ulong userId, bool union)
    {
        foreach (var party in PartyManager.Discover(userId, Contacts(userId, union)))
        {
            if (JsonDb.GetUser(party.Leader) is not { } leader) continue;
            yield return new NetAvailableParty
            {
                User = LobbyHandler.CreateWholeUserDataFromDbUser(leader),
                PartyId = party.Id,
                Code = party.Code
            };
        }
    }
}

[GameRequest("/partymatch/listblockuserinparty")]
public class ListBlockUserInParty : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqListBlockUserInParty>();
        await WriteDataAsync(new ResListBlockUserInParty());
    }
}

[GameRequest("/partymatch/startpartymatch")]
public class StartPartyMatch : LobbyMessage
{
    private static readonly ILog log = LogManager.GetLogger(typeof(StartPartyMatch));

    protected override async Task HandleAsync()
    {
        ReqStartPartyMatch req = await ReadData<ReqStartPartyMatch>();
        User user = GetUser();
        ResStartPartyMatch response = new();
        var party = PartyManager.Get(req.PartyId);
        if (party != null)
        {
            party.Started = true;
            foreach (var member in party.Members)
            {
                string ticket = $"{party.Id}-{member}";
                MatchService.Register(ticket, party.Id, party.Members.Count);
                response.UserTicketIds.Add(new UserTicketModel { Usn = (long)member, TicketId = ticket });
            }
        }
        log.Info($"[Coop] user {user.ID} started party match {req.PartyId} event {req.EventId} type {req.MatchType}");
        await WriteDataAsync(response);
    }
}

[GameRequest("/event/multiraid/startmatch")]
public class StartMatch : LobbyMessage
{
    private static readonly ILog log = LogManager.GetLogger(typeof(StartMatch));

    protected override async Task HandleAsync()
    {
        ReqStartMatch req = await ReadData<ReqStartMatch>();
        User user = GetUser();
        log.Info($"[Coop] user {user.ID} started random match event {req.EventId} type {req.MatchType}");
        string ticket = $"solo-{user.ID}-{DateTime.UtcNow.Ticks}";
        MatchService.Register(ticket, ticket, 1);
        await WriteDataAsync(new ResStartMatch { TicketId = ticket, Result = StartMatchResult.Success });
    }
}

[GameRequest("/event/multiraid/getmultiraidrewardedcount")]
public class GetMultiRaidRewardedCount : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetMultiRaidRewardedCount>();
        GetUser().ResetableData.MultiRaidRewardedCount.TryGetValue(req.EventId, out int done);
        await WriteDataAsync(new ResGetMultiRaidRewardedCount { RewardedCount = done });
    }
}

[GameRequest("/event/multiraid/clear")]
public class ClearMultiRaid : LobbyMessage
{
    private static readonly ILog log = LogManager.GetLogger(typeof(ClearMultiRaid));

    protected override async Task HandleAsync()
    {
        ReqClearMultiRaid req = await ReadData<ReqClearMultiRaid>();
        User user = GetUser();
        log.Info($"[Coop] user {user.ID} cleared multiraid event {req.EventId} match {req.MatchId} damage {req.Damage}");
        ResClearMultiRaid response = new() { IsReward = false };
        user.MultiRaidBestDamage.TryGetValue(req.EventId, out long best);
        if (req.Damage > best) { user.MultiRaidBestDamage[req.EventId] = req.Damage; JsonDb.Save(); }
        var raid = MultiRaidHelper.RaidForEvent(req.EventId);
        if (raid != null)
        {
            user.ResetableData.MultiRaidRewardedCount.TryGetValue(req.EventId, out int done);
            int limit = raid.RewardLimitCount > 0 ? raid.RewardLimitCount : 3;
            if (done < limit)
            {
                int rewardId = GameData.Instance.GetConditionReward(raid.ConditionRewardGroup, req.Damage);
                if (rewardId != 0)
                {
                    response.IsReward = true;
                    response.RewardData = RewardUtils.RegisterRewardsForUser(user, rewardId);
                    user.ResetableData.MultiRaidRewardedCount[req.EventId] = done + 1;
                    JsonDb.Save();
                }
                else log.Warn($"[Coop] no reward for damage {req.Damage} in group {raid.ConditionRewardGroup}");
            }
        }
        else log.Warn($"[Coop] no multi raid data for event {req.EventId}");
        foreach (long usn in req.UsnList)
            response.UserDataList.Add(LobbyHandler.CreateWholeUserDataFromDbUser((ulong)usn));
        await WriteDataAsync(response);
    }
}

[GameRequest("/event/multiraid/getrankingtopuser")]
public class GetMultiRaidRankingTopUser : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetMultiRaidRankingTopUser>();
        var ranking = MultiRaidHelper.Ranking(req.EventId);
        var res = new ResGetMultiRaidRankingTopUser();
        res.TopRankingList.AddRange(ranking.Take(100));
        await WriteDataAsync(res);
    }
}

[GameRequest("/event/multiraid/getuserranking")]
public class GetMultiRaidUserRanking : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqGetMultiRaidUserRanking>();
        var ranking = MultiRaidHelper.Ranking(req.EventId);
        var res = new ResGetMultiRaidUserRanking { Total = ranking.Count };
        if (ranking.FirstOrDefault(r => r.User.Usn == (long)GetUser().ID) is { } mine) res.UserRanking = mine;
        await WriteDataAsync(res);
    }
}

[GameRequest("/user/getwholeuserdata")]
public class GetWholeUserData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetWholeUserData req = await ReadData<ReqGetWholeUserData>();
        await WriteDataAsync(new ResGetWholeUserData { User = LobbyHandler.CreateWholeUserDataFromDbUser((ulong)req.TargetUsn) });
    }
}

[GameRequest("/partymatch/listblockuser")]
public class ListBlockUser : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqListBlockUserInParty>();
        await WriteDataAsync(new ResListBlockUserInParty());
    }
}


public static class MultiRaidHelper
{
    /// <summary>Every player's best damage for an event, highest first.</summary>
    public static List<NetMultiRaidRankingData> Ranking(int eventId)
    {
        var rows = JsonDb.Instance.Users
            .Select(u => (u, dmg: u.MultiRaidBestDamage.TryGetValue(eventId, out var d) ? d : 0))
            .Where(x => x.dmg > 0)
            .OrderByDescending(x => x.dmg)
            .ToList();
        return rows.Select((x, i) => new NetMultiRaidRankingData
        {
            Rank = i + 1,
            Score = x.dmg,
            User = LobbyHandler.CreateWholeUserDataFromDbUser(x.u),
        }).ToList();
    }

    /// <summary>The multi raid an event plays: its co-op event row points at the raid id.</summary>
    public static MultiRaidRecord? RaidForEvent(int eventId)
    {
        var coop = GameData.Instance.CooperationEvents.Values.FirstOrDefault(c => c.EventId == eventId && c.ContentsType == CooperationEventContentsType.MultiRaid);
        if (coop == null) return null;
        GameData.Instance.MultiRaids.TryGetValue(coop.ContentsValue, out var raid);
        return raid;
    }
}
