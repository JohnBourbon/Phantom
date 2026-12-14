using System.Net;
using System.Net.Sockets;
using log4net;

namespace Phantom.Server.LobbyServer.PartyMatch;

/// <summary>
/// Co-op room server, first stage: the game connects here after matchmaking (NetAssignment Host/Port)
/// with a protocol that is not in the lobby protos. This listener accepts TCP and UDP on the room port
/// and logs every packet so the protocol can be worked out from real traffic.
/// </summary>
public class CoopRoomProbe : BackgroundService
{
    public const int Port = 9700;
    private static readonly ILog log = LogManager.GetLogger(typeof(CoopRoomProbe));

    // TCP on this port is Kestrel (HTTP/2, see Program.cs); this service only watches UDP.
    protected override Task ExecuteAsync(CancellationToken stop) => RunUdp(stop);

    /// <summary>
    /// Logs a gRPC call from the game (service/method path, headers, and each message) and keeps the
    /// stream open until the game closes it, then answers UNIMPLEMENTED.
    /// </summary>
    private static string Hex(ReadOnlySpan<byte> data) =>
        Convert.ToHexString(data[..Math.Min(data.Length, 512)]) + (data.Length > 512 ? "..." : "");

    public static Task HandleGrpcAsync(Microsoft.AspNetCore.Http.HttpContext ctx) => CoopHubs.HandleAsync(ctx);

    private static async Task RunUdp(CancellationToken stop)
    {
        UdpClient udp;
        try { udp = new UdpClient(Port); }
        catch (Exception ex)
        {
            log.Warn($"[CoopRoom] UDP {Port} unavailable: {ex.Message}");
            return;
        }
        log.Info($"[CoopRoom] listening on UDP {Port}");
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var r = await udp.ReceiveAsync(stop);
                log.Info($"[CoopRoom] UDP {r.RemoteEndPoint} {r.Buffer.Length} bytes: {Hex(r.Buffer)}");
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { log.Info($"[CoopRoom] UDP error: {ex.Message}"); }
        }
        udp.Dispose();
    }
}
