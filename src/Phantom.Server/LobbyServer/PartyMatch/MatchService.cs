using System.Collections.Concurrent;
using System.Net;
using log4net;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Phantom.Server.LobbyServer.PartyMatch;

/// <summary>
/// Co-op match server (the game's MatchWebClient, JSON over HTTPS at ResGetServerInfo.MatchUrl):
/// Match/GetTicketStatus, GetMatchStatus, AcceptMatch, CancelMatch, GetAssignment.
/// Every ticket is matched at once with the rest of its party, and everyone is accepted.
/// </summary>
public static class MatchService
{
    private static readonly ILog log = LogManager.GetLogger(typeof(MatchService));
    private record Ticket(string MatchId, int Players);
    private static readonly ConcurrentDictionary<string, Ticket> Tickets = new();
    /// <summary>Solo (random) tickets whose player pressed Accept on the "match found" popup.</summary>
    private static readonly ConcurrentDictionary<string, bool> Accepted = new();

    public static void Register(string ticketId, string matchId, int players) =>
        Tickets[ticketId] = new Ticket(matchId, Math.Max(1, players));

    public static string? MatchIdForTicket(string ticketId) => Tickets.TryGetValue(ticketId, out var t) ? t.MatchId : null;

    public static int ExpectedPlayers(string matchId) =>
        Tickets.Values.Where(t => t.MatchId == matchId).Select(t => t.Players).DefaultIfEmpty(1).Max();

    public static bool IsMatchPath(PathString path) => path.Value?.Contains("/Match/", StringComparison.OrdinalIgnoreCase) == true;

    public static async Task HandleAsync(HttpContext ctx)
    {
        string body = await new StreamReader(ctx.Request.Body).ReadToEndAsync();
        string op = ctx.Request.Path.Value![(ctx.Request.Path.Value!.LastIndexOf('/') + 1)..];
        log.Info($"[Match] {op} {body}");
        JObject req;
        try { req = JObject.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body); } catch { req = []; }
        string ticket = (string?)req.GetValue("TicketId", StringComparison.OrdinalIgnoreCase) ?? "";
        var t = Tickets.GetValueOrDefault(ticket) ?? new Ticket(ticket, 1);
        object? res = op switch
        {
            "GetTicketStatus" => new { MatchId = t.MatchId },
            "GetMatchStatus" => new
            {
                MatchId = t.MatchId,
                // Random matches show an accept popup: report "waiting" until the player accepts.
                ListAcceptStatus = Enumerable.Repeat(ticket.StartsWith("solo-") && !Accepted.ContainsKey(ticket) ? 0 : 1, t.Players).ToList(),
                MatchedAt = DateTime.UtcNow,
            },
            "AcceptMatch" => Accept(ticket),
            "GetAssignment" => new { RoomIp = RoomHost(ctx), Port = CoopRoomProbe.Port, RoomId = t.MatchId },
            _ => new { },
        };
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsync(JsonConvert.SerializeObject(res));
    }

    private static object Accept(string ticket)
    {
        Accepted[ticket] = true;
        return new { };
    }

    public static string RoomHost(HttpContext? ctx)
    {
        IPAddress? local = ctx?.Connection.LocalIpAddress;
        if (local != null && local.IsIPv4MappedToIPv6) local = local.MapToIPv4();
        if (local != null && !IPAddress.IsLoopback(local)) return local.ToString();
        // Came through a local relay. A tunnel to the internet (frp, a VPS) hands out its public
        // address so players outside this network can reach the room; otherwise use the LAN address.
        var publicHost = Utils.GameConfig.Root.PublicRoomHost?.Trim();
        if (!string.IsNullOrEmpty(publicHost)) return publicHost;
        var lan = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)
                && (a.ToString().StartsWith("192.168.") || a.ToString().StartsWith("10.") || a.ToString().StartsWith("172.")));
        return lan?.ToString() ?? ctx?.Request.Host.Host ?? "127.0.0.1";
    }
}
