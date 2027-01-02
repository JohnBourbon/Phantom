using System.Collections.Concurrent;
using log4net;
using Microsoft.AspNetCore.Http;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.PartyMatch;

/// <summary>Co-op real-time hubs: IPartyHub (party lobby), IRoomHub (character select), ISpotHub (battle relay).</summary>
public static class CoopHubs
{
    private static readonly ILog log = LogManager.GetLogger(typeof(CoopHubs));
    private static readonly ConcurrentDictionary<string, List<HubConnection>> Groups = new();

    private static List<HubConnection> Group(string hub, string room) => Groups.GetOrAdd(hub + "/" + room, _ => []);
    private static HubConnection[] Members(HubConnection c) { var g = Group(c.Hub, c.Room); lock (g) return [.. g]; }

    private static Task ToAll(HubConnection c, string m, params object?[] a) => Task.WhenAll(Members(c).Select(x => x.SendAsync(m, a)));
    private static Task ToOthers(HubConnection c, string m, params object?[] a) => Task.WhenAll(Members(c).Where(x => x != c).Select(x => x.SendAsync(m, a)));

    public static async Task HandleAsync(HttpContext ctx)
    {
        string hub = ctx.Request.Path.Value!.Trim('/').Split('/')[0];
        var c = new HubConnection { Hub = hub, Ctx = ctx };
        long.TryParse(ctx.Request.Headers["usn"].ToString(), out c.Usn);
        c.Room = ctx.Request.Headers["roomname"].ToString();
        log.Info($"[Hub] {hub} connect usn={c.Usn} room={c.Room} from {ctx.Connection.RemoteIpAddress}");

        // Hub streams stay open with little traffic: drop Kestrel's minimum data rates, which abort them after ~5 s.
        if (ctx.Features.Get<Microsoft.AspNetCore.Server.Kestrel.Core.Features.IHttpMinRequestBodyDataRateFeature>() is { } inRate) inRate.MinDataRate = null;
        if (ctx.Features.Get<Microsoft.AspNetCore.Server.Kestrel.Core.Features.IHttpMinResponseDataRateFeature>() is { } outRate) outRate.MinDataRate = null;
        log.Info($"[Hub] {hub} headers: {string.Join(" | ", ctx.Request.Headers.Where(h => h.Key is not ("user-agent" or "te")).Select(h => $"{h.Key}={h.Value}"))}");
        ctx.Response.ContentType = "application/grpc";
        ctx.Response.Headers["x-magiconion-streaminghub-version"] = "2";
        ctx.Response.AppendTrailer("grpc-status", "0");
        await ctx.Response.StartAsync();
        await ctx.Response.Body.FlushAsync();

        try
        {
            await foreach (var (msgId, methodId, args, raw) in c.ReadAsync(ctx.RequestAborted))
            {
                object? result;
                bool dispatched = true;
                try { result = await DispatchAsync(c, methodId, args, raw); }
                catch (Exception ex)
                {
                    Logging.WriteLine($"[Coop] {hub} method {Names.GetValueOrDefault(methodId)} failed in room {c.Room}: {ex.Message}");
                    result = null;
                    dispatched = false;
                }
                if (msgId >= 0)
                {
                    await c.RespondAsync(msgId, methodId, result);
                    if (c.Hub == "IRoomHub" && methodId == HubConnection.MethodId("JoinAsync") &&
                        result is object?[] { Length: > 0 })
                    {
                        c.RoomRosterReceived = true;
                        _ = SendRoomSetup(c, PublicCoopQueue.GetConfirmedRoom(c.Room));
                    }
                }
                if (dispatched && c.PublicBattleRoom != null && Names.GetValueOrDefault(methodId) is { } spotMethod)
                {
                    if (spotMethod is "JoinSpotHub" or "Reconnected")
                        await CompletePublicSpotJoin(c, spotMethod == "Reconnected");
                    else if (spotMethod == "StartSpot")
                        await StartPublicSpot(c);
                }
            }
        }
        finally
        {
            log.Info($"[Hub] {hub} disconnect usn={c.Usn} room={c.Room}");
            if (PublicCoopQueue.IsPublicId(c.Room))
                Logging.WriteLine($"[Coop] {hub} disconnected: player {c.Usn}, room {c.Room}.");
            await OnDisconnectAsync(c);
        }
    }

    private static readonly Dictionary<int, string> Names = new[]
    {
        "JoinAsync", "LeaveAsync", "SendFixChat", "StartMatch", "ChangeLeader", "ChangePublicOption", "KickUserAsync",
        "AnnounceEventEnded", "AnnouncePartyBreakUp", "CancelMatch", "GetPartyHubData", "SendPing", "AnnounceBlockedUser",
        "ForceMatch", "ChangeCharacterAsync", "ReadyAsync", "EnableNoMasterChange", "JoinSpotHub", "Reconnected",
        "StartSpot", "GetSpotEvents",
    }.ToDictionary(HubConnection.MethodId);

    private static async Task<object?> DispatchAsync(HubConnection c, int methodId, object? args, byte[] raw)
    {
        string name = Names.GetValueOrDefault(methodId, methodId.ToString());
        log.Info($"[Hub] {c.Hub} usn={c.Usn} -> {name}");
        return c.Hub switch
        {
            "IPartyHub" => await Party(c, name, args),
            "IRoomHub" => await Room(c, name, args),
            "ISpotHub" => await Spot(c, name, args, raw),
            _ => null,
        };
    }

    private static void Join(HubConnection c, string room)
    {
        c.Room = room;
        var g = Group(c.Hub, room);
        lock (g) { g.RemoveAll(x => x.Usn == c.Usn); g.Add(c); }
    }

    private static async Task OnDisconnectAsync(HubConnection c)
    {
        var g = Group(c.Hub, c.Room);
        bool removed; lock (g) removed = g.Remove(c);
        if (!removed) return;
        if (c.Hub == "IPartyHub") await ToAll(c, "OnLeave", c.Usn, PartyData(c.Room));
        if (c.Hub == "IRoomHub") await ToAll(c, "OnPlayerDisconnect", RoomIndex(c));
        if (c.Hub == "ISpotHub") await ToAll(c, "OnDisconnected", c.State);
    }

    // ---------------- IPartyHub ----------------
    private static readonly ConcurrentDictionary<string, object?[]> PartyPlayers = new(); // key room/usn -> PartyPlayerShareInfo

    private static object?[] PartyData(string room)
    {
        var party = PartyManager.Get(room);
        var infos = PartyPlayers.Where(kv => kv.Key.StartsWith(room + "/")).Select(kv => kv.Value)
            .OrderBy(p => Mp.I(p[1])).Cast<object?>().ToArray();
        return [infos, (long)(party?.Leader ?? 0), party?.IsPublic ?? true];
    }

    private static async Task<object?> Party(HubConnection c, string name, object? a)
    {
        switch (name)
        {
            case "JoinAsync":
            {
                string room = Mp.S(Mp.At(a, 0));
                long user = Mp.L(Mp.At(a, 1));
                if (user <= 0 || c.Usn != user) return null;
                int slot = PartyManager.GetMemberSlot(room, (ulong)user);
                if (slot < 0) return null;
                var info = (object?[])Mp.Arr(Mp.At(a, 2)).Clone();
                if (info.Length < 4) Array.Resize(ref info, 4);
                info[0] = c.Usn; info[1] = slot; info[2] ??= Mp.S(Mp.At(a, 3));
                PartyPlayers[room + "/" + c.Usn] = info;
                Join(c, room);
                await ToOthers(c, "OnJoin", (object)info);
                return PartyData(room);
            }
            case "LeaveAsync":
                PartyPlayers.TryRemove(c.Room + "/" + c.Usn, out _);
                await OnDisconnectAsync(c);
                return null;
            case "GetPartyHubData": return PartyData(c.Room);
            case "SendFixChat": await ToAll(c, "OnGetFixChat", c.Usn, Mp.I(a)); return null;
            case "StartMatch":
            {
                var tickets = Mp.At(a, 0); string host = Mp.S(Mp.At(a, 1)); int type = Mp.I(Mp.At(a, 2));
                await ToAll(c, "OnStartMatch", tickets, host, type);
                return null;
            }
            case "ChangeLeader":
            {
                long leader = Mp.L(a);
                if (leader > 0 && PartyManager.SetLeader(c.Room, (ulong)c.Usn, (ulong)leader))
                    await ToAll(c, "OnChangeLeader", leader);
                return null;
            }
            case "ChangePublicOption":
            {
                if ((Mp.At(a, 0) ?? a) is bool isPublic && PartyManager.SetPublic(c.Room, (ulong)c.Usn, isPublic))
                    await ToAll(c, "OnChangePublicOption", isPublic);
                return null;
            }
            case "KickUserAsync": await ToAll(c, "OnKicked", Mp.L(Mp.At(a, 0))); return null;
            case "AnnounceEventEnded": await ToAll(c, "OnAnnouncedEventEnded"); return null;
            case "AnnouncePartyBreakUp": await ToAll(c, "OnAnnouncedPartyBreakUp"); return null;
            case "CancelMatch": await ToAll(c, "OnSomeOneCancelMatch", c.Usn); return null;
            case "AnnounceBlockedUser": await ToAll(c, "OnAnnounceBlockedUser", Mp.At(a, 0) ?? a); return null;
            case "ForceMatch": await ToAll(c, "OnForceMatch", Mp.Arr(a)); return null;
            default: return null;
        }
    }

    // ---------------- IRoomHub ----------------
    private static int RoomIndex(HubConnection c) => c.State is object?[] p ? Mp.I(p[1]) : 0;

    private static object?[] RoomPlayers(HubConnection c) =>
        Members(c).Select(x => x.State).OfType<object?[]>().OrderBy(p => Mp.I(p[1])).Cast<object?>().ToArray();

    private static async Task<object?> Room(HubConnection c, string name, object? a)
    {
        switch (name)
        {
            case "JoinAsync":
            {
                string room = Mp.S(Mp.At(a, 0)); c.Usn = Mp.L(Mp.At(a, 1));
                if (string.IsNullOrEmpty(room))
                    room = c.Room;
                var publicRoom = PublicCoopQueue.GetConfirmedRoom(room);
                int publicSlot = publicRoom?.SlotOf(c.Usn) ?? -1;
                if (PublicCoopQueue.IsPublicId(room) && publicSlot < 0)
                    return Array.Empty<object>();
                var info = (object?[])Mp.Arr(Mp.At(a, 2)).Clone();
                if (info.Length < 8) Array.Resize(ref info, 8);
                c.RoomSetupSent = false;
                c.RoomRosterReceived = false;
                info[0] = c.Usn; info[1] = publicSlot;
                info[3] = false; info[6] = false;
                info[7] ??= Array.Empty<object>();
                c.State = info;
                Join(c, room);
                if (publicRoom == null)
                {
                    info[1] = Array.IndexOf(Members(c), c);
                    await ToOthers(c, "OnJoin", (object)info);
                    return RoomPlayers(c);
                }

                var group = Group(c.Hub, room);
                lock (group)
                {
                    c.KnownRoomPlayers.Clear();
                    foreach (var member in group)
                        c.KnownRoomPlayers.Add(member.Usn);
                    return RoomPlayers(c);
                }
            }
            case "ChangeCharacterAsync":
            {
                if (c.State is object?[] p) p[2] = Mp.At(a, 1);
                await ToAll(c, "OnChangeCharacter", RoomIndex(c), Mp.At(a, 1)); return null;
            }
            case "ReadyAsync":
            {
                bool ready = Mp.B(Mp.At(a, 1));
                if (c.State is object?[] p) p[3] = ready;
                await ToAll(c, "OnPlayerReady", RoomIndex(c), ready);
                if (PublicCoopQueue.GetConfirmedRoom(c.Room) is { } publicRoom)
                {
                    await EnterPublicBattleWhenReady(c, publicRoom);
                    return null;
                }
                var all = Members(c);
                int expected = MatchService.ExpectedPlayers(c.Room);
                if (all.Length >= expected && all.All(x => x.State is object?[] q && Mp.B(q[3])))
                    await ToAll(c, "OnEnterBattle");
                return null;
            }
            default: return null;
        }
    }

    private static async Task SendRoomSetup(HubConnection c, PublicCoopQueue.Room? room)
    {
        try
        {
            // Give the client time to apply the JoinAsync roster before the native bot callbacks.
            await Task.Delay(300, c.Ctx.RequestAborted);
            if (room != null)
            {
                await SyncPublicRoomRoster(c);
                for (int i = 0; i < room.BotTids.Count; i++)
                    await c.SendAsync("OnAddBot", room.HumanCount + i, room.BotTids[i], $"Bot {i + 1}");
            }
            await c.SendAsync("OnTimerStart", DateTime.UtcNow);
            if (room != null)
            {
                c.RoomSetupSent = true;
                await EnterPublicBattleWhenReady(c, room);
            }
        }
        catch (OperationCanceledException) when (c.Ctx.RequestAborted.IsCancellationRequested)
        {
            // The player left before the character selection screen was ready.
        }
        catch (Exception ex)
        {
            log.Warn($"[Coop] Failed to initialize character selection for room {c.Room}.", ex);
        }
    }

    private static Task SyncPublicRoomRoster(HubConnection c)
    {
        var group = Group(c.Hub, c.Room);
        var updates = new List<(HubConnection Recipient, object Info)>();
        lock (group)
        {
            foreach (var recipient in group.Where(x => x.RoomRosterReceived))
            {
                foreach (var player in group)
                    if (player.State is object?[] info && recipient.KnownRoomPlayers.Add(player.Usn))
                        updates.Add((recipient, info));
            }
        }

        return Task.WhenAll(updates.Select(x => x.Recipient.SendAsync("OnJoin", x.Info)));
    }

    private static Task EnterPublicBattleWhenReady(HubConnection c, PublicCoopQueue.Room room)
    {
        var connected = Members(c);
        return connected.Length == room.HumanCount &&
               connected.All(x => x.RoomSetupSent && x.State is object?[] p && Mp.B(p[3])) &&
               room.TryEnterBattle()
            ? ToAll(c, "OnEnterBattle") : Task.CompletedTask;
    }

    // ---------------- ISpotHub ----------------
    private sealed class SpotRoom
    {
        public int Version;
        public int Expected = 1;
        public bool PublicBattleStarted;
        public readonly HashSet<long> Started = [];
        public readonly List<byte[]> History = [];
    }
    private static readonly ConcurrentDictionary<string, SpotRoom> Spots = new();

    private static byte[] VersionsArgs(List<byte[]> infos, int version)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        var w = new MessagePack.MessagePackWriter(buf);
        w.WriteArrayHeader(2);
        w.WriteArrayHeader(infos.Count);
        foreach (var i in infos) w.WriteRaw(i);
        w.Write(version);
        w.Flush();
        return buf.WrittenSpan.ToArray();
    }

    private static async Task<object?> Spot(HubConnection c, string name, object? a, byte[] rawArgs)
    {
        switch (name)
        {
            case "JoinSpotHub":
            case "Reconnected":
            {
                string ticket = Mp.S(Mp.At(a, 0));
                var myData = Mp.At(a, 1);
                long declaredUser = Mp.Arr(myData) is { Length: > 6 } ud ? Mp.L(ud[6]) : c.Usn;
                var assignment = PublicCoopQueue.AssignmentFor(ticket, c.Room, declaredUser);
                if (assignment is { } publicMatch)
                {
                    c.Usn = publicMatch.UserId;
                    c.State = myData;
                    c.PublicBattleRoom = publicMatch.Room;
                    Join(c, publicMatch.Room.Id);
                    return null;
                }
                if (PublicCoopQueue.IsPublicId(ticket) || PublicCoopQueue.IsPublicId(c.Room))
                {
                    Logging.WriteLine($"[Coop] Battle join rejected: no confirmed room for player {declaredUser}, room {c.Room}.");
                    return null;
                }

                c.Usn = declaredUser;
                c.State = myData;
                string room = MatchService.MatchIdForTicket(ticket) ?? (c.Room.Length > 0 ? c.Room : ticket);
                Join(c, room);
                var s = Spots.GetOrAdd(room, _ => new SpotRoom());
                if (name == "JoinSpotHub") s.Expected = Math.Max(1, Mp.I(Mp.At(a, 2)));
                var members = Members(c);
                var master = members.OrderBy(m => Array.IndexOf(members, m)).First();
                await c.SendAsync("OnChangedMasterClient", master.State);
                if (name == "Reconnected")
                {
                    List<byte[]> hist; lock (s) hist = [.. s.History];
                    await c.SendRawAsync("OnGetServerEventVersions", VersionsArgs(hist, s.Version));
                }
                else if (members.Length >= s.Expected) await ToAll(c, "OnChangedMasterClient", master.State);
                return null;
            }
            case "StartSpot":
            {
                if (PublicCoopQueue.IsPublicId(c.Room))
                {
                    if (c.PublicBattleRoom == null)
                        Logging.WriteLine($"[Coop] Battle start received before a valid join: player {c.Usn}, room {c.Room}.");
                    return null;
                }
                var s = Spots.GetOrAdd(c.Room, _ => new SpotRoom());
                bool go; lock (s) { s.Started.Add(c.Usn); go = s.Started.Count >= s.Expected; }
                if (go)
                    await ToAll(c, "OnGetStartSpot");
                return null;
            }
            case "GetSpotEvents":
            {
                // Relay the events byte-for-byte: re-encoding them changes integer formats the game rejects.
                var s = Spots.GetOrAdd(c.Room, _ => new SpotRoom());
                var members = Members(c);
                var perTarget = members.ToDictionary(m => m, _ => new List<byte[]>());
                int version;
                var r = new MessagePack.MessagePackReader(rawArgs);
                if (r.NextMessagePackType == MessagePack.MessagePackType.Array)
                {
                    // one parameter, so the arguments are the event list itself
                    int count = r.ReadArrayHeader();
                    lock (s)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            var evRaw = System.Buffers.BuffersExtensions.ToArray(r.ReadRaw());
                            var er = new MessagePack.MessagePackReader(evRaw);
                            int fields = er.ReadArrayHeader(); er.Skip(); er.Skip();
                            int broadcast = fields > 2 ? er.ReadInt32() : 0;
                            var infoBuf = new System.Buffers.ArrayBufferWriter<byte>();
                            var w = new MessagePack.MessagePackWriter(infoBuf);
                            w.WriteArrayHeader(3); w.WriteRaw(evRaw); w.Write(c.Usn); w.Write(++s.Version); w.Flush();
                            var info = infoBuf.WrittenSpan.ToArray();
                            s.History.Add(info);
                            foreach (var m in members)
                            {
                                bool self = m == c;
                                if (broadcast == 0 || (broadcast is 1 or 3 && self) || (broadcast == 2 && !self))
                                    perTarget[m].Add(info);
                            }
                        }
                        version = s.Version;
                    }
                }
                else lock (s) version = s.Version;
                await Task.WhenAll(perTarget.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key.SendRawAsync("OnGetServerEventVersions", VersionsArgs(kv.Value, version))));
                return null;
            }
            default: return null;
        }
    }

    private static async Task CompletePublicSpotJoin(HubConnection c, bool reconnecting)
    {
        var room = c.PublicBattleRoom!;
        var s = Spots.GetOrAdd(room.Id, _ => new SpotRoom());
        var connected = Members(c);
        Logging.WriteLine($"[Coop] Battle join: player {c.Usn}, room {room.Id}, {connected.Length}/{room.HumanCount} real players.");

        if (connected.Length == room.HumanCount)
        {
            var master = connected.MinBy(m => room.SlotOf(m.Usn))!;
            await ToAll(c, "OnChangedMasterClient", master.State);
        }
        if (reconnecting)
        {
            byte[] history;
            lock (s) history = VersionsArgs(s.History, s.Version);
            await c.SendRawAsync("OnGetServerEventVersions", history);
        }
    }

    private static async Task StartPublicSpot(HubConnection c)
    {
        var room = c.PublicBattleRoom!;
        var s = Spots.GetOrAdd(room.Id, _ => new SpotRoom());
        HubConnection[] start;
        int ready;
        lock (s)
        {
            c.PublicBattleReady = true;
            var members = Members(c);
            ready = members.Count(m => m.PublicBattleReady);
            if (ready == room.HumanCount)
                s.PublicBattleStarted = true;
            start = s.PublicBattleStarted
                ? members.Where(m => m.PublicBattleReady && !m.PublicBattleStartSent).ToArray() : [];
            foreach (var member in start)
                member.PublicBattleStartSent = true;
        }

        Logging.WriteLine($"[Coop] Battle ready: player {c.Usn}, room {room.Id}, {ready}/{room.HumanCount} real players. Starting {start.Length} clients.");
        await Task.WhenAll(start.Select(m => m.SendAsync("OnGetStartSpot")));
    }
}
