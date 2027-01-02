using Microsoft.AspNetCore.Http;
using Phantom.Server.Data;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.PartyMatch;

internal static class CoopMatchmaking
{
    private const string Prefix = "public-coop-";
    private static readonly TimeSpan SearchWindow = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ConfirmationWindow = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan PollLifetime = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan RoomLifetime = TimeSpan.FromHours(1);
    private static readonly object Gate = new();
    private static readonly Dictionary<string, Ticket> Tickets = [];
    private static readonly Dictionary<ulong, Ticket> QueuedUsers = [];
    private static readonly Dictionary<string, Match> Rooms = [];

    private sealed class Ticket(ulong userId, int eventId, MatchType mode, DateTime now)
    {
        internal string Id { get; } = Prefix + Guid.NewGuid().ToString("N");
        internal ulong UserId { get; } = userId;
        internal int EventId { get; } = eventId;
        internal MatchType Mode { get; } = mode;
        internal DateTime QueuedAt { get; } = now;
        internal DateTime? LastPollAt { get; set; }
        internal Match? Room { get; set; }
        internal bool Accepted { get; set; }
    }

    internal sealed class Room(string id, long[] players, int[] botTids)
    {
        private int enteredBattle;

        internal string Id { get; } = id;
        internal int HumanCount => players.Length;
        internal IReadOnlyList<int> BotTids => botTids;
        internal int SlotOf(long player) => Array.IndexOf(players, player);
        internal bool TryEnterBattle() => Interlocked.Exchange(ref enteredBattle, 1) == 0;
    }

    private sealed class Match(Ticket[] humans, int[] botTids, DateTime matchedAt)
    {
        internal string Id { get; } = Prefix + Guid.NewGuid().ToString("N");
        internal List<Ticket> Humans { get; } = [.. humans];
        internal int[] BotTids { get; set; } = botTids;
        internal DateTime MatchedAt { get; } = matchedAt;
        internal Room? BattleRoom { get; set; }
    }

    internal static bool IsManagedId(string id) => id.StartsWith(Prefix, StringComparison.Ordinal);

    internal static string Enqueue(ulong userId, int eventId, MatchType mode)
    {
        lock (Gate)
        {
            var now = DateTime.UtcNow;
            Expire(now);
            if (QueuedUsers.TryGetValue(userId, out var previous))
                Cancel(previous, "retry");

            var ticket = new Ticket(userId, eventId, mode, now);
            Tickets.Add(ticket.Id, ticket);
            QueuedUsers.Add(userId, ticket);
            return ticket.Id;
        }
    }

    internal static Room? GetConfirmedRoom(string roomId)
    {
        lock (Gate)
            return Rooms.GetValueOrDefault(roomId)?.BattleRoom;
    }

    internal static UserTicketModel[] RegisterParty(ulong[] members, int eventId, MatchType mode)
    {
        lock (Gate)
        {
            var now = DateTime.UtcNow;
            Expire(now);
            int vacancies = PartyManager.MaxMembers - members.Length;
            var humans = members.Select(id => new Ticket(id, eventId, mode, now) { Accepted = true }).ToArray();
            foreach (var human in humans)
                Tickets.Add(human.Id, human);
            var match = CreateMatch(humans, BotPresets(vacancies), now);
            ConfirmIfReady(match);
            return humans.Select(x => new UserTicketModel { Usn = (long)x.UserId, TicketId = x.Id }).ToArray();
        }
    }

    internal static (Room Room, long UserId)? AssignmentFor(string ticketId, string roomHint, long userId)
    {
        lock (Gate)
        {
            if (Tickets.GetValueOrDefault(ticketId) is { Room.BattleRoom: { } battleRoom } ticket)
                return (battleRoom, (long)ticket.UserId);

            var room = (Rooms.GetValueOrDefault(ticketId) ?? Rooms.GetValueOrDefault(roomHint))?.BattleRoom;
            return room != null && room.SlotOf(userId) >= 0 ? (room, userId) : null;
        }
    }

    internal static (int Status, object? Response) Poll(string ticketId, string matchId, string operation,
        bool? accept, string host)
    {
        lock (Gate)
        {
            var now = DateTime.UtcNow;
            Expire(now);
            bool cancel = operation is "CancelMatch" or "CancelTicketPool" || (operation == "AcceptMatch" && accept == false);
            if (!Tickets.TryGetValue(ticketId, out var ticket))
                return cancel ? (StatusCodes.Status200OK, new object()) : (StatusCodes.Status404NotFound, null);

            if (cancel)
            {
                bool cancelsSearch = ticket.Room == null && matchId.Length == 0;
                bool cancelsMatch = ticket.Room is { BattleRoom: null } pending &&
                    operation != "CancelTicketPool" && pending.Id == matchId;
                if (cancelsSearch || cancelsMatch)
                    Cancel(ticket, operation);
                return (StatusCodes.Status200OK, new object());
            }

            if (operation == "GetTicketStatus")
            {
                if (ticket.Room == null && ticket.LastPollAt == null)
                    Logging.WriteLine($"[Coop] Public search started: event {ticket.EventId}, player {ticket.UserId}, mode {ticket.Mode}.");
                ticket.LastPollAt = now;
                if (ticket.Room == null)
                    TryMatch(ticket, now);
                // The client waits only while MatchId is null. An empty string starts match-status polling.
                return (StatusCodes.Status200OK, new { MatchId = ticket.Room?.Id });
            }

            if (ticket.Room is not { } match || !string.Equals(match.Id, matchId, StringComparison.Ordinal))
                return (StatusCodes.Status404NotFound, null);

            switch (operation)
            {
                case "GetMatchStatus":
                    ticket.LastPollAt = now;
                    ReplaceDisconnectedPlayers(match, now);
                    return (StatusCodes.Status200OK, new
                    {
                        MatchId = match.Id,
                        ListAcceptStatus = match.Humans.Select(x => x.Accepted ? 1 : 0)
                            .Concat(match.BotTids.Select(_ => 1)).ToArray(),
                        match.MatchedAt
                    });
                case "AcceptMatch":
                    if (!ticket.Accepted)
                    {
                        ticket.Accepted = true;
                        ConfirmIfReady(match);
                    }
                    return (StatusCodes.Status200OK, new object());
                case "GetAssignment" when match.BattleRoom != null:
                    Logging.WriteLine($"[Coop] Match assignment: player {ticket.UserId}, room {match.Id}.");
                    return (StatusCodes.Status200OK, new { RoomIp = host, Port = CoopRoomProbe.Port, RoomId = match.Id });
                default:
                    return (StatusCodes.Status409Conflict, null);
            }
        }
    }

    private static void TryMatch(Ticket requester, DateTime now)
    {
        var humans = QueuedUsers.Values.Where(x =>
                x.Room == null && x.EventId == requester.EventId && x.Mode == requester.Mode &&
                x.LastPollAt is { } lastPoll && now - lastPoll <= PollLifetime)
            .OrderBy(x => x.QueuedAt).ThenBy(x => x.UserId).Take(PartyManager.MaxMembers).ToArray();
        int vacancies = PartyManager.MaxMembers - humans.Length;
        int[] bots = [];
        if (vacancies > 0)
        {
            if (requester.Mode != MatchType.Normal || now - humans[0].QueuedAt < SearchWindow)
                return;

            bots = BotPresets(vacancies);
            if (bots.Length != vacancies)
                return;
        }

        var match = CreateMatch(humans, bots, now);
        Logging.WriteLine($"[Coop] Public match {match.Id}: event {requester.EventId}, {humans.Length} players, {bots.Length} bots.");
    }

    private static Match CreateMatch(Ticket[] humans, int[] bots, DateTime now)
    {
        var match = new Match(humans, bots, now);
        Rooms.Add(match.Id, match);
        foreach (var ticket in humans)
            ticket.Room = match;
        return match;
    }

    private static int[] BotPresets(int count)
    {
        if (count <= 0)
            return [];

        var presets = GameData.Instance.BotCharacterTable.Values
            .Where(x => x.BotCategory == BotCategory.CooperationEvent)
            .GroupBy(x => x.GroupId).Where(x => x.Count() >= count)
            .OrderBy(x => x.Key).FirstOrDefault();
        return presets?.OrderBy(x => x.Slot).Take(count).Select(x => x.Id).ToArray() ?? [];
    }

    private static void Expire(DateTime now)
    {
        foreach (var ticket in QueuedUsers.Values.Where(x => x.Room == null && now - x.QueuedAt >= TicketLifetime).ToArray())
            RemoveTicket(ticket);
        foreach (var match in Rooms.Values.Where(x =>
                     now - x.MatchedAt >= (x.BattleRoom != null ? RoomLifetime : ConfirmationWindow)).ToArray())
            RemoveMatch(match);
    }

    private static void ReplaceDisconnectedPlayers(Match match, DateTime now)
    {
        if (match.BattleRoom != null || match.Humans[0].Mode != MatchType.Normal || now - match.MatchedAt < PollLifetime)
            return;

        foreach (var human in match.Humans.Where(x => !x.Accepted && now - x.LastPollAt > PollLifetime).ToArray())
        {
            if (!TryReplaceWithBot(match, human, "confirmation polling stopped"))
                break;
        }
    }

    private static void Cancel(Ticket ticket, string reason)
    {
        if (ticket.Room is not { } match)
        {
            RemoveTicket(ticket);
            return;
        }

        if (ticket.Mode != MatchType.Normal || !TryReplaceWithBot(match, ticket, reason))
            RemoveMatch(match);
    }

    private static bool TryReplaceWithBot(Match match, Ticket ticket, string reason)
    {
        if (match.BattleRoom != null || match.Humans.Count <= 1)
            return false;

        int vacancies = PartyManager.MaxMembers - match.Humans.Count + 1;
        int[] bots = BotPresets(vacancies);
        if (bots.Length != vacancies)
            return false;

        match.Humans.Remove(ticket);
        match.BotTids = bots;
        RemoveTicket(ticket);
        Logging.WriteLine($"[Coop] Public match {match.Id}: player {ticket.UserId} left ({reason}), filled seat with a bot.");
        ConfirmIfReady(match);
        return true;
    }

    private static void ConfirmIfReady(Match match)
    {
        if (match.Humans.Any(x => !x.Accepted))
            return;

        match.BattleRoom = new Room(match.Id, match.Humans.Select(x => (long)x.UserId).ToArray(), match.BotTids);
        foreach (var human in match.Humans)
            RemoveQueuedUser(human);
        Logging.WriteLine($"[Coop] Match {match.Id} confirmed: {match.Humans.Count} players, {match.BotTids.Length} bots.");
    }

    private static void RemoveTicket(Ticket ticket)
    {
        Tickets.Remove(ticket.Id);
        RemoveQueuedUser(ticket);
    }

    private static void RemoveQueuedUser(Ticket ticket)
    {
        if (QueuedUsers.GetValueOrDefault(ticket.UserId) == ticket)
            QueuedUsers.Remove(ticket.UserId);
    }

    private static void RemoveMatch(Match match)
    {
        Rooms.Remove(match.Id);
        foreach (var ticket in match.Humans)
            RemoveTicket(ticket);
    }
}
