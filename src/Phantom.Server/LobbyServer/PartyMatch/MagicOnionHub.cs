using System.Buffers;
using System.Buffers.Binary;
using MessagePack;
using log4net;
using Microsoft.AspNetCore.Http;

namespace Phantom.Server.LobbyServer.PartyMatch;

/// <summary>
/// Minimal MagicOnion StreamingHub server (wire format v2): gRPC duplex stream "/{Hub}/Connect" carrying
/// MessagePack arrays. Client: [msgId, methodId, args] (or [methodId, args] for fire-and-forget).
/// Server: [msgId, methodId, result] for responses, [methodId, args] for broadcasts.
/// Method ids are FNV1a-32 hashes of the method names.
/// </summary>
public sealed class HubConnection
{
    private static readonly ILog log = LogManager.GetLogger(typeof(HubConnection));
    public static readonly MessagePackSerializerOptions Options = MessagePackSerializerOptions.Standard;

    public required string Hub;
    public required HttpContext Ctx;
    public long Usn;
    public string Room = "";
    public object? State;
    public volatile bool RoomSetupSent;
    internal volatile bool RoomRosterReceived;
    internal readonly HashSet<long> KnownRoomPlayers = [];
    internal CoopMatchmaking.Room? BattleRoom;
    internal bool BattleReady;
    internal bool BattleStartSent;
    internal volatile bool BattleEventsReady;
    private readonly SemaphoreSlim writeLock = new(1, 1);

    public static int MethodId(string name)
    {
        uint h = 2166136261;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(name)) { h ^= b; h *= 16777619; }
        return unchecked((int)h);
    }

    public static byte[] Pack(object? value) => MessagePackSerializer.Serialize<object?>(value, Options);

    private static byte[] Args(object?[] args) => args.Length switch
    {
        0 => Pack(null),
        1 => Pack(args[0]),
        _ => Pack(args),
    };

    public delegate void Build(ref MessagePackWriter w);

    private async Task WriteFrameAsync(Build build)
    {
        var buf = new ArrayBufferWriter<byte>();
        var w = new MessagePackWriter(buf);
        build(ref w);
        w.Flush();
        byte[] frame = new byte[5 + buf.WrittenCount];
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1), buf.WrittenCount);
        buf.WrittenSpan.CopyTo(frame.AsSpan(5));
        await writeLock.WaitAsync();
        try
        {
            await Ctx.Response.Body.WriteAsync(frame);
            await Ctx.Response.Body.FlushAsync();
        }
        catch (Exception ex) { log.Info($"[Hub] write to {Usn} failed: {ex.Message}"); }
        finally { writeLock.Release(); }
    }

    public Task SendAsync(string method, params object?[] args)
    {
        byte[] raw = Args(args);
        log.Debug($"[Hub] {Hub} -> {Usn} {method}");
        return WriteFrameAsync((ref MessagePackWriter w) => { w.WriteArrayHeader(2); w.Write(MethodId(method)); w.WriteRaw(raw); });
    }

    /// <summary>Broadcast whose argument bytes are already MessagePack-encoded.</summary>
    public Task SendRawAsync(string method, byte[] rawArgs) =>
        WriteFrameAsync((ref MessagePackWriter w) => { w.WriteArrayHeader(2); w.Write(MethodId(method)); w.WriteRaw(rawArgs); });

    public Task RespondAsync(int msgId, int methodId, object? result)
    {
        byte[] raw = Pack(result);
        return WriteFrameAsync((ref MessagePackWriter w) => { w.WriteArrayHeader(3); w.Write(msgId); w.Write(methodId); w.WriteRaw(raw); });
    }

    /// <summary>Reads the gRPC frames of the request body and yields (msgId or -1, methodId, decoded args).</summary>
    public async IAsyncEnumerable<(int msgId, int methodId, object? args, byte[] raw)> ReadAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var body = Ctx.Request.Body;
        var pending = new MemoryStream();
        var buf = new byte[65536];
        while (true)
        {
            int n;
            try { n = await body.ReadAsync(buf, ct); } catch { yield break; }
            if (n <= 0) yield break;
            pending.Write(buf, 0, n);
            while (true)
            {
                var data = pending.GetBuffer().AsMemory(0, (int)pending.Length);
                if (data.Length < 5) break;
                int len = BinaryPrimitives.ReadInt32BigEndian(data.Span[1..5]);
                if (data.Length < 5 + len) break;
                var msg = data.Slice(5, len).ToArray();
                var rest = data[(5 + len)..].ToArray();
                pending.SetLength(0); pending.Write(rest);
                (int, int, object?, byte[]) parsed;
                try { parsed = Parse(msg); }
                catch (Exception ex) { log.Warn($"[Hub] {Hub} bad message from {Usn}: {ex.Message} {Convert.ToHexString(msg)}"); continue; }
                yield return parsed;
            }
        }
    }

    private static (int, int, object?, byte[]) Parse(byte[] msg)
    {
        var r = new MessagePackReader(msg);
        int count = r.ReadArrayHeader();
        int msgId = -1;
        if (count == 3) msgId = r.ReadInt32();
        int methodId = r.ReadInt32();
        var raw = r.ReadRaw().ToArray();
        return (msgId, methodId, MessagePackSerializer.Deserialize<object?>(raw, Options), raw);
    }
}

public static class Mp
{
    public static object?[] Arr(object? o) => o as object?[] ?? [];
    public static long L(object? o) => o == null ? 0 : Convert.ToInt64(o);
    public static int I(object? o) => o == null ? 0 : Convert.ToInt32(o);
    public static bool B(object? o) => o is bool b && b;
    public static string S(object? o) => o as string ?? "";
    public static object? At(object? o, int i) { var a = Arr(o); return i < a.Length ? a[i] : null; }
}
