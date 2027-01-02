using System.Net;
using log4net;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Phantom.Server.LobbyServer.PartyMatch;

/// <summary>
/// Co-op match server (the game's MatchWebClient, JSON over HTTPS at ResGetServerInfo.MatchUrl):
/// Match/GetTicketStatus, GetMatchStatus, AcceptMatch, CancelMatch, GetAssignment.
/// Party tickets skip the public queue and are preaccepted.
/// </summary>
public static class MatchService
{
    private static readonly ILog log = LogManager.GetLogger(typeof(MatchService));
    public static bool IsMatchPath(PathString path) => path.Value?.Contains("/Match/", StringComparison.OrdinalIgnoreCase) == true;

    public static async Task HandleAsync(HttpContext ctx)
    {
        string body = await new StreamReader(ctx.Request.Body).ReadToEndAsync();
        string op = ctx.Request.Path.Value![(ctx.Request.Path.Value!.LastIndexOf('/') + 1)..];
        log.Info($"[Match] {op}");
        JObject req;
        try { req = JObject.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body); } catch { req = []; }
        string ticket = (string?)req.GetValue("TicketId", StringComparison.OrdinalIgnoreCase) ?? "";
        if (CoopMatchmaking.IsManagedId(ticket))
        {
            string matchId = (string?)req.GetValue("MatchId", StringComparison.OrdinalIgnoreCase) ?? "";
            bool? accept = (bool?)req.GetValue("Accept", StringComparison.OrdinalIgnoreCase);
            var (status, response) = CoopMatchmaking.Poll(ticket, matchId, op, accept,
                op == "GetAssignment" ? RoomHost(ctx) : "");
            ctx.Response.StatusCode = status;
            if (status != StatusCodes.Status200OK)
                Utils.Logging.WriteLine($"[Coop] Match operation {op} returned HTTP {status}.");
            if (response != null)
            {
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync(JsonConvert.SerializeObject(response));
            }
            return;
        }
        object? res = op switch
        {
            "GetTicketStatus" => new { MatchId = ticket },
            "GetMatchStatus" => new
            {
                MatchId = ticket,
                ListAcceptStatus = new[] { 1 },
                MatchedAt = DateTime.UtcNow,
            },
            "GetAssignment" => new { RoomIp = RoomHost(ctx), Port = CoopRoomProbe.Port, RoomId = ticket },
            _ => new { },
        };
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsync(JsonConvert.SerializeObject(res));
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
