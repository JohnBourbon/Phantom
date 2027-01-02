using Microsoft.AspNetCore.Http;
using Phantom.Server.Data;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.PartyMatch;

internal static class PublicCoopQueue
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
        internal DateTime LastPollAt { get; set; } = now;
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

    private sealed record Match(Room BattleRoom, Ticket[] Humans, DateTime MatchedAt)
    {
        internal bool Confirmed => Humans.All(x => x.Accepted);
    }

    internal static bool IsPublicId(string id) => id.StartsWith(Prefix, StringComparison.Ordinal);

    internal static string Enqueue(ulong userId, int eventId, MatchType mode)
    {
        lock (Gate)
        {
            var now = DateTime.UtcNow;
            Expire(now);
            if (QueuedUsers.TryGetValue(userId, out var previous))
                Cancel(previous);

            var ticket = new Ticket(userId, eventId, mode, now);
            Tickets.Add(ticket.Id, ticket);
            QueuedUsers.Add(userId, ticket);
            return ticket.Id;
        }
    }

    internal static Room? GetConfirmedRoom(string roomId)
    {
        lock (Gate)
            return Rooms.GetValueOrDefault(roomId) is { Confirmed: true } match ? match.BattleRoom : null;
    }

    internal static (Room Room, long UserId)? AssignmentFor(string ticketId, string roomHint, long userId)
    {
        lock (Gate)
        {
            if (Tickets.GetValueOrDefault(ticketId) is { Room: { Confirmed: true } match } ticket)
                return (match.BattleRoom, (long)ticket.UserId);

            var room = Rooms.GetValueOrDefault(ticketId) ?? Rooms.GetValueOrDefault(roomHint);
            return room is { Confirmed: true } && room.BattleRoom.SlotOf(userId) >= 0
                ? (room.BattleRoom, userId) : null;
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
                // Pool cancellation only applies while searching. After a match has been found,
                // use the match cancellation or a declined acceptance for that same room.
                bool cancelsCurrentMatch = operation != "CancelTicketPool" &&
                    (string.IsNullOrEmpty(matchId) || matchId == ticket.Room?.BattleRoom.Id);
                if (ticket.Room == null || (!ticket.Room.Confirmed && cancelsCurrentMatch))
                    Cancel(ticket);
                return (StatusCodes.Status200OK, new object());
            }

            if (operation == "GetTicketStatus")
            {
                ticket.LastPollAt = now;
                if (ticket.Room == null)
                    TryMatch(ticket, now);
                return (StatusCodes.Status200OK, new { MatchId = ticket.Room?.BattleRoom.Id ?? "" });
            }

            if (ticket.Room is not { } match || !string.Equals(match.BattleRoom.Id, matchId, StringComparison.Ordinal))
                return (StatusCodes.Status404NotFound, null);

            switch (operation)
            {
                case "GetMatchStatus":
                    return (StatusCodes.Status200OK, new
                    {
                        MatchId = match.BattleRoom.Id,
                        ListAcceptStatus = match.Humans.Select(x => x.Accepted ? 1 : 0)
                            .Concat(match.BattleRoom.BotTids.Select(_ => 1)).ToArray(),
                        match.MatchedAt
                    });
                case "AcceptMatch":
                    ticket.Accepted = true;
                    if (match.Confirmed)
                        foreach (var human in match.Humans)
                            if (QueuedUsers.GetValueOrDefault(human.UserId) == human)
                                QueuedUsers.Remove(human.UserId);
                    return (StatusCodes.Status200OK, new object());
                case "GetAssignment" when match.Confirmed:
                    Logging.WriteLine($"[Coop] Public assignment: player {ticket.UserId}, room {match.BattleRoom.Id}.");
                    return (StatusCodes.Status200OK, new { RoomIp = host, Port = CoopRoomProbe.Port, RoomId = match.BattleRoom.Id });
                default:
                    return (StatusCodes.Status409Conflict, null);
            }
        }
    }

    private static void TryMatch(Ticket requester, DateTime now)
    {
        var humans = QueuedUsers.Values.Where(x =>
                x.Room == null && x.EventId == requester.EventId && x.Mode == requester.Mode &&
                now - x.LastPollAt <= PollLifetime)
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

        var room = new Room(Prefix + Guid.NewGuid().ToString("N"), humans.Select(x => (long)x.UserId).ToArray(), bots);
        var match = new Match(room, humans, now);
        Rooms.Add(room.Id, match);
        foreach (var ticket in humans)
            ticket.Room = match;
        Logging.WriteLine($"[Coop] Public match {room.Id}: event {requester.EventId}, {humans.Length} players, {bots.Length} bots.");
    }

    private static int[] BotPresets(int count)
    {
        var presets = GameData.Instance.BotCharacterTable.Values
            .Where(x => x.BotCategory == BotCategory.CooperationEvent)
            .GroupBy(x => x.GroupId).Where(x => x.Count() >= count)
            .OrderBy(x => x.Key).FirstOrDefault();
        return presets?.OrderBy(x => x.Slot).Take(count).Select(x => x.Id).ToArray() ?? [];
    }

    private static void Expire(DateTime now)
    {
        foreach (var ticket in QueuedUsers.Values.Where(x => x.Room == null && now - x.QueuedAt >= TicketLifetime).ToArray())
            Cancel(ticket);
        foreach (var match in Rooms.Values.Where(x =>
                     now - x.MatchedAt >= (x.Confirmed ? RoomLifetime : ConfirmationWindow)).ToArray())
            RemoveMatch(match);
    }

    private static void Cancel(Ticket ticket)
    {
        if (ticket.Room is { } match)
        {
            RemoveMatch(match);
            return;
        }

        Tickets.Remove(ticket.Id);
        QueuedUsers.Remove(ticket.UserId);
    }

    private static void RemoveMatch(Match match)
    {
        Rooms.Remove(match.BattleRoom.Id);
        foreach (var ticket in match.Humans)
        {
            Tickets.Remove(ticket.Id);
            if (QueuedUsers.GetValueOrDefault(ticket.UserId) == ticket)
                QueuedUsers.Remove(ticket.UserId);
        }
    }
}
