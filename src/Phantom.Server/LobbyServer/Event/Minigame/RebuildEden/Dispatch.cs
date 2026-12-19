using Google.Protobuf;
using System.Security.Cryptography;

namespace Phantom.Server.LobbyServer.Event.Minigame.RebuildEden;

[GameRequest("/event/minigame/rebuildeden/log/dispatch")]
public sealed class Dispatch : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqLogRebuildEdenDispatch>();
        var nonce = ctx?.Items["AuthenticatedPacketNonce"] as string;
        // A multipart subrequest may arrive without its own encrypted envelope.
        var receipt = nonce == null
            ? "body:" + Convert.ToHexString(SHA256.HashData(req.ToByteArray()))
            : "packet:" + nonce;
        EdenActions.Record(GetUser(), state => EdenActions.Dispatch(state, req.DispatchId, req.Result, receipt));
        await WriteDataAsync(new ResLogRebuildEdenDispatch());
    }
}
