using Microsoft.EntityFrameworkCore;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Friend;

internal sealed class FriendService(User user, GameContext context, IReadOnlyDictionary<ulong, string> guildNames)
{
    private const int MaxFriends = 30;
    private const int MaxRequests = 30;
    private const int MaxBlocked = 30;
    private const int MaxClaims = 15;
    private const int PointsPerGift = 2;
    private const int FixedBatchReceivePoints = 100;

    // In the client, state 1 appears in the friend list and state 2 appears
    // under Sent regardless of the Type value.
    private enum RelationshipState { Accepted = 1, Sent = 2, Received = 3 }
    private enum RequestDirection { Incoming = 1, Outgoing = 2 }
    private enum GiftState { Unavailable, Available, Claimed }

    private readonly FriendState state = JsonDb.Instance.Friends.Copy();
    private readonly DateTime now = DateTime.UtcNow;
    private Dictionary<ulong, NetWholeUserData>? profiles;

    private ulong Me => user.ID;
    private DateTime Day => now.AddHours(-JsonDb.Instance.ResetHourUtcTime).Date
        .AddHours(JsonDb.Instance.ResetHourUtcTime);
    private DateTime PreviousDay => Day.AddDays(-1);

    private Dictionary<ulong, NetWholeUserData> Profiles => profiles ??= LoadProfiles();

    private Dictionary<ulong, NetWholeUserData> LoadProfiles()
    {
        var names = context.Users.AsNoTracking().Select(x => new { x.ID, x.Nickname })
            .ToDictionary(x => x.ID, x => x.Nickname);
        return JsonDb.Instance.Users.Where(x => x.ID <= long.MaxValue && names.ContainsKey(x.ID)).ToDictionary(x => x.ID, x =>
            new NetWholeUserData
            {
                Usn = checked((long)x.ID),
                Server = 1001,
                Nickname = names[x.ID] ?? "",
                GuildName = guildNames.GetValueOrDefault(x.ID) ?? "",
                Lv = x.userPointData.UserLevel,
                Icon = x.ProfileIconId,
                IconPrism = x.ProfileIconIsPrism,
                Frame = x.ProfileFrame,
                UserTitleId = x.TitleId,
                LastActionAt = x.LastLogin.Ticks
            });
    }

    private bool Exists(ulong id) => id != 0 && Profiles.ContainsKey(id);

    private NetWholeUserData GetProfileWithTeamCombat(ulong id)
    {
        var profile = Profiles[id];
        if (JsonDb.GetUser(id) is { } player)
            profile.TeamCombat = NetUtils.GetDisplayedTeamCombat(player);
        return profile;
    }

    private bool Blocked(ulong first, ulong second) => state.Blocks.Any(x =>
        (x.Owner == first && x.Target == second) || (x.Owner == second && x.Target == first));
    private FriendRelationship? Relationship(ulong id) => state.Relationships.FirstOrDefault(x =>
        x.Includes(Me) && x.Other(Me) == id);
    private int FriendCount(ulong id) => state.Relationships.Count(x => x.Includes(id)
        && x.AcceptedAt.HasValue && Exists(x.Other(id)));
    private int SentToday => state.Gifts.Count(x => x.Sender == Me && x.SentDay == Day);
    private int ClaimedToday => state.Gifts.Count(x => x.Recipient == Me && x.ClaimedDay == Day);

    private IEnumerable<ulong> AcceptedFriends() => state.Relationships
        .Where(x => x.Includes(Me) && x.AcceptedAt.HasValue)
        .Select(x => x.Other(Me)).Where(x => Exists(x) && !Blocked(Me, x));

    private IEnumerable<FriendGift> EligibleGifts() => state.Gifts
        .Where(x => x.Recipient == Me && x.SentDay == PreviousDay && !x.Revoked && x.ClaimedDay == null);

    public ResGetFriendData Get()
    {
        var eligible = EligibleGifts().Select(x => x.Sender).ToHashSet();
        var response = new ResGetFriendData
        {
            SendFriendshipCount = SentToday,
            ReceiveFriendshipCount = ClaimedToday,
            StackedFriendshipCount = Math.Min(MaxClaims - ClaimedToday, eligible.Count) * PointsPerGift,
            TodayFriendshipCount = state.Gifts.Count(x => x.Recipient == Me && x.SentDay == Day && !x.Revoked) * PointsPerGift
        };

        foreach (var relationship in state.Relationships.Where(x => x.Includes(Me)))
        {
            ulong other = relationship.Other(Me);
            if (!Exists(other) || Blocked(Me, other))
                continue;

            bool accepted = relationship.AcceptedAt.HasValue;
            bool sentByMe = relationship.Sender == Me;
            bool claimed = state.Gifts.Any(x => x.Sender == other && x.Recipient == Me && x.ClaimedDay == Day);
            response.Friend.Add(new NetUserFriendData
            {
                User = GetProfileWithTeamCombat(other),
                State = (int)(accepted ? RelationshipState.Accepted
                    : sentByMe ? RelationshipState.Sent : RelationshipState.Received),
                Type = accepted ? 0 : (int)(sentByMe ? RequestDirection.Outgoing : RequestDirection.Incoming),
                IsSend = accepted && SentToday < MaxFriends && !state.Gifts.Any(x =>
                    x.Sender == Me && x.Recipient == other && x.SentDay == Day),
                ReceiveState = (int)(claimed ? GiftState.Claimed :
                    eligible.Contains(other) && ClaimedToday < MaxClaims ? GiftState.Available : GiftState.Unavailable)
            });
        }

        foreach (var block in state.Blocks.Where(x => x.Owner == Me && Exists(x.Target)))
            response.Blacklist.Add(new NetUserFriendData { User = GetProfileWithTeamCombat(block.Target) });

        // The client uses today's pending points to enable Send & Receive, even before they can be claimed.
        if (!response.Friend.Any(friend => friend.State == (int)RelationshipState.Accepted &&
            (friend.IsSend || friend.ReceiveState == (int)GiftState.Available)))
            response.TodayFriendshipCount = 0;

        return response;
    }

    public IEnumerable<NetWholeUserData> Find(string? search = null)
    {
        return Profiles.Where(x => x.Key != Me && !Blocked(Me, x.Key) && Relationship(x.Key) == null
                && FriendCount(x.Key) < MaxFriends && (search == null
                    || (ulong.TryParse(search, out var id) ? x.Key == id
                        : search.Length > 0 && x.Value.Nickname.Contains(search, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(x => x.Value.LastActionAt).ThenBy(x => x.Value.Usn).Take(30)
            .Select(x => GetProfileWithTeamCombat(x.Key)).ToArray();
    }

    public RequestFriendResult Request(ulong target)
    {
        if (!Exists(target))
            return RequestFriendResult.FriendNotExist;
        if (target == Me || Blocked(Me, target))
            return RequestFriendResult.FriendException;
        var existing = Relationship(target);
        if (existing != null)
            return !existing.AcceptedAt.HasValue && existing.Recipient == Me
                ? RequestFriendResult.FriendReceived : RequestFriendResult.FriendException;
        if (FriendCount(Me) >= MaxFriends || FriendCount(target) >= MaxFriends)
            return RequestFriendResult.FriendOverflow;
        if (state.Relationships.Count(x => x.Sender == Me && !x.AcceptedAt.HasValue && Exists(x.Recipient)) >= MaxRequests)
            return RequestFriendResult.RequestOverflow;
        if (state.Relationships.Count(x => x.Recipient == target && !x.AcceptedAt.HasValue && Exists(x.Sender)) >= MaxRequests)
            return RequestFriendResult.ReceiveOverflow;

        state.Relationships.Add(new(Me, target, now, null));
        Save();
        return RequestFriendResult.Success;
    }

    private AcceptFriendResult Resolve(ulong target, bool accept)
    {
        if (!Exists(target))
            return AcceptFriendResult.FriendNotExist;
        if (Blocked(Me, target))
            return AcceptFriendResult.FriendException;
        var request = Relationship(target);
        if (request == null || request.Recipient != Me || request.AcceptedAt.HasValue)
            return AcceptFriendResult.RequestCancelled;
        if (accept && FriendCount(Me) >= MaxFriends)
            return AcceptFriendResult.FriendOverflow;
        if (accept && FriendCount(target) >= MaxFriends)
            return AcceptFriendResult.TargetOverflow;

        if (accept)
            state.Relationships[state.Relationships.IndexOf(request)] = request with { AcceptedAt = now };
        else
            state.Relationships.Remove(request);
        return AcceptFriendResult.Success;
    }

    public ResAcceptFriend Accept(ulong target, bool accept)
    {
        var response = new ResAcceptFriend { Result = Resolve(target, accept) };
        if (response.Result == AcceptFriendResult.Success)
        {
            if (accept)
                response.Friend = GetProfileWithTeamCombat(target);
            Save();
        }
        return response;
    }

    public void AcceptAll(bool accept)
    {
        bool changed = false;
        foreach (var request in state.Relationships.Where(x => x.Recipient == Me && !x.AcceptedAt.HasValue)
            .OrderBy(x => x.RequestedAt).ToArray())
            changed |= Resolve(request.Sender, accept) == AcceptFriendResult.Success;
        if (changed)
            Save();
    }

    public CancelRequestFriendResult Cancel(ulong target)
    {
        var request = Relationship(target);
        if (!Exists(target) && request == null)
            return CancelRequestFriendResult.FriendNotExist;
        if (request == null || request.Sender != Me || request.AcceptedAt.HasValue)
            return CancelRequestFriendResult.RequestCancelled;
        state.Relationships.Remove(request);
        Save();
        return CancelRequestFriendResult.Success;
    }

    public DeleteFriendResult Delete(ulong target)
    {
        if (!RemoveFriend(target))
            return DeleteFriendResult.FriendNotExist;
        Save();
        return DeleteFriendResult.Success;
    }

    public void DeleteAll(IEnumerable<ulong> targets)
    {
        bool changed = false;
        foreach (ulong target in targets.Distinct())
            changed |= RemoveFriend(target);
        if (changed)
            Save();
    }

    private bool RemoveFriend(ulong target)
    {
        var relationship = Relationship(target);
        if (relationship?.AcceptedAt == null)
            return false;
        state.Relationships.Remove(relationship);
        RevokeGifts(target);
        return true;
    }

    private void RevokeGifts(ulong target)
    {
        for (int i = 0; i < state.Gifts.Count; i++)
        {
            var gift = state.Gifts[i];
            if (gift.ClaimedDay == null && ((gift.Sender == Me && gift.Recipient == target)
                || (gift.Sender == target && gift.Recipient == Me)))
                state.Gifts[i] = gift with { Revoked = true };
        }
    }

    public AddBlacklistResult Block(ulong target)
    {
        if (!Exists(target))
            return AddBlacklistResult.FriendNotExist;
        if (target == Me)
            return AddBlacklistResult.FriendException;
        var block = new FriendBlock(Me, target);
        if (state.Blocks.Contains(block))
            return AddBlacklistResult.FriendIsBlacklist;
        if (state.Blocks.Count(x => x.Owner == Me && Exists(x.Target)) >= MaxBlocked)
            return AddBlacklistResult.BlacklistOverflow;

        state.Blocks.Add(block);
        var relationship = Relationship(target);
        if (relationship != null)
            state.Relationships.Remove(relationship);
        RevokeGifts(target);
        Save();
        return AddBlacklistResult.Success;
    }

    public ClearBlacklistResult Unblock(ulong target)
    {
        if (!state.Blocks.Remove(new(Me, target)))
            return ClearBlacklistResult.FriendNotExist;
        Save();
        return ClearBlacklistResult.Success;
    }

    private bool QueueGift(ulong target)
    {
        if (SentToday >= MaxFriends || state.Gifts.Any(x => x.Sender == Me
            && x.Recipient == target && x.SentDay == Day))
            return false;
        state.Gifts.Add(new(Me, target, Day));
        return true;
    }

    public FriendshipPointResult Send(ulong target)
    {
        if (!AcceptedFriends().Contains(target))
            return FriendshipPointResult.FriendNotExist;
        if (!QueueGift(target))
            return FriendshipPointResult.FriendException;
        Save(sends: 1);
        return FriendshipPointResult.Success;
    }

    private void Claim(FriendGift gift)
    {
        state.Gifts[state.Gifts.IndexOf(gift)] = gift with { ClaimedDay = Day };
    }

    public FriendshipPointResult Obtain(ulong target)
    {
        if (!AcceptedFriends().Contains(target))
            return FriendshipPointResult.FriendNotExist;
        if (ClaimedToday >= MaxClaims)
            return FriendshipPointResult.FriendException;
        var gift = EligibleGifts().FirstOrDefault(x => x.Sender == target);
        if (gift == null)
            return FriendshipPointResult.Expired;
        Claim(gift);
        Save(claims: 1);
        return FriendshipPointResult.Success;
    }

    public ResAllFriendshipPoint SendAndObtainAll()
    {
        var friends = AcceptedFriends().ToHashSet();
        var response = new ResAllFriendshipPoint();
        foreach (ulong target in friends.OrderBy(x => x))
        {
            if (QueueGift(target))
                response.SendCount++;
        }

        var gifts = EligibleGifts().Where(x => friends.Contains(x.Sender))
            .OrderBy(x => x.Sender).Take(MaxClaims - ClaimedToday).ToArray();
        foreach (var gift in gifts)
        {
            Claim(gift);
            response.Senders.Add(GetProfileWithTeamCombat(gift.Sender));
        }
        response.ReceiveCount = gifts.Length;
        if (response.SendCount > 0 || response.ReceiveCount > 0)
        {
            int? fixedPoints = response.ReceiveCount > 0 && user.FixedSocialPointsOnBatchReceive
                ? FixedBatchReceivePoints
                : null;
            Save(response.SendCount, response.ReceiveCount, fixedPoints);
        }
        else
            response.Result = FriendshipPointResult.FriendException;
        return response;
    }

    private void Save(int sends = 0, int claims = 0, int? pointsOverride = null)
    {
        state.Gifts.RemoveAll(x => x.SentDay < PreviousDay);
        AddTrigger(Trigger.SendFriendShipPoint, sends);
        AddTrigger(Trigger.GetFriendShipPoint, claims);
        JsonDb.SaveFriends(context, state, user, pointsOverride ?? claims * PointsPerGift);
    }

    private void AddTrigger(Trigger type, int count)
    {
        if (count > 0)
            context.Triggers.Add(new TriggerModelNew
            {
                UserId = Me,
                Type = type,
                Value = count,
                CreatedAt = TriggerModelNew.GetStoredTimestamp(now)
            });
    }
}
