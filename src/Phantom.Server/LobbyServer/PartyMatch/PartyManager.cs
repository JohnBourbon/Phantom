using System.Collections.Concurrent;
using System.Net;
using log4net;
using Microsoft.AspNetCore.Http;

namespace Phantom.Server.LobbyServer.PartyMatch;

public class CoopParty
{
    public string Id = Guid.NewGuid().ToString("N");
    public string Code = "";
    public int EventId;
    public ulong Leader;
    public List<ulong> Members = [];
    public bool Started;
    public DateTime CreatedAt = DateTime.UtcNow;
}

public record CoopInvitation(ulong From, ulong To, string PartyId, int EventId, DateTime At);

/// <summary>In-memory co-op parties (they only live while players are in the lobby).</summary>
public static class PartyManager
{
    public const int MaxMembers = 5;
    private static readonly ILog log = LogManager.GetLogger(typeof(PartyManager));
    private static readonly ConcurrentDictionary<string, CoopParty> Parties = new();
    private static readonly ConcurrentDictionary<ulong, List<CoopInvitation>> Invitations = new();
    private static readonly object Gate = new();

    public static CoopParty Create(ulong leader, int eventId)
    {
        lock (Gate)
        {
            LeaveAll(leader);
            string code;
            do code = Random.Shared.Next(10000000, 100000000).ToString();
            while (Parties.Values.Any(p => p.Code == code));
            var party = new CoopParty { Code = code, EventId = eventId, Leader = leader, Members = [leader] };
            Parties[party.Id] = party;
            log.Info($"[Coop] user {leader} created party {party.Id} code {code} event {eventId}");
            return party;
        }
    }

    internal static (string Id, string Code, ulong Leader)[] Discover(ulong userId, HashSet<ulong> contacts)
    {
        lock (Gate)
        {
            return Parties.Values
                .Where(p => contacts.Contains(p.Leader) && !p.Started && p.Members.Count < MaxMembers &&
                    !p.Members.Contains(userId))
                .OrderByDescending(p => p.CreatedAt)
                .Select(p => (p.Id, p.Code, p.Leader))
                .ToArray();
        }
    }

    public static CoopParty? Get(string id) => Parties.GetValueOrDefault(id);
    public static CoopParty? GetByCode(string code) => Parties.Values.FirstOrDefault(p => p.Code == code.Trim());

    public static JoinPartyError Join(CoopParty party, ulong user)
    {
        lock (Gate)
        {
            if (party.Members.Contains(user)) return JoinPartyError.Success;
            if (party.Started) return JoinPartyError.AlreadyStarted;
            if (party.Members.Count >= MaxMembers) return JoinPartyError.FullParty;
            LeaveAll(user);
            party.Members.Add(user);
            log.Info($"[Coop] user {user} joined party {party.Id}");
            return JoinPartyError.Success;
        }
    }

    private static void LeaveAll(ulong user)
    {
        foreach (var p in Parties.Values.Where(p => p.Members.Contains(user)).ToList())
        {
            p.Members.Remove(user);
            if (p.Members.Count == 0) Parties.TryRemove(p.Id, out _);
            else if (p.Leader == user) p.Leader = p.Members[0];
        }
    }

    public static InvitePartyError Invite(ulong from, ulong to, CoopParty party)
    {
        var list = Invitations.GetOrAdd(to, _ => []);
        lock (list)
        {
            if (party.Members.Contains(to)) return InvitePartyError.AlreadyInParty;
            if (list.Any(i => i.PartyId == party.Id)) return InvitePartyError.AlreadyInvited;
            list.Add(new CoopInvitation(from, to, party.Id, party.EventId, DateTime.UtcNow));
        }
        return InvitePartyError.Success;
    }

    public static List<CoopInvitation> InvitationsFor(ulong user)
    {
        if (!Invitations.TryGetValue(user, out var list)) return [];
        lock (list)
        {
            list.RemoveAll(i => !Parties.ContainsKey(i.PartyId) || DateTime.UtcNow - i.At > TimeSpan.FromMinutes(10));
            return [.. list];
        }
    }

    /// <summary>Address the game connects to for the party's room: this server, on the room port.</summary>
    public static NetPartyAssignment Assignment(CoopParty party, HttpContext? ctx) => new()
    {
        PartyId = party.Id,
        Assignment = new NetAssignment { Host = MatchService.RoomHost(ctx), Port = CoopRoomProbe.Port },
    };

}
