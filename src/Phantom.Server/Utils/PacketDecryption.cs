using ASodium;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Phantom.Server.Utils;

public class PacketDecryption
{
    // ASodium's XChaCha20Poly1305 wrapper is not safe to call concurrently; serialize all
    // AEAD operations behind one lock so concurrent lobby requests decrypt/encrypt cleanly.
    internal static readonly object CryptoLock = new();

    // ---------------------------------------------------------------------------
    // Diagnostic build notes (2026-11-03):
    // NIKKE 153.6.10 sends AEAD-framed requests (Content-Encoding: gzip,enc) whose
    // session key never matched the key Phantom derived from the handshake, so every
    // encrypted request used to fail MAC verification silently (server continued with
    // an empty body and the client finally showed "System error" at the enter-lobby
    // sync). This build:
    //  - buffers the full request body so pristine bytes can always be captured,
    //  - parses the CBOR frame: 0x59 <len:2> | 0x83 0x01 | <len:2> token | 0x58 0x18 nonce | ciphertext
    //  - tries a family of (key, AAD) candidates, including swapped libsodium kx halves
    //    and recomputed kx from the static server keypair + token's client pk
    //  - writes atomic forensic dumps for BOTH failures and successes (rotated, capped)
    //  - restores the plaintext into ctx.Request.Body on success (normal behavior);
    //    on failure leaves the body empty (same tolerance as the previous build).
    // ---------------------------------------------------------------------------

    public static async Task<PacketDecryptResponse> DecryptOrReturnContentAsync(HttpContext ctx)
    {
        string path = ctx.Request.Path.ToString();
        string? encoding = ctx.Request.Headers.ContentEncoding.FirstOrDefault();

        if (encoding == "gzip,enc")
        {
            using MemoryStream rawBuf = new();
            await ctx.Request.Body.CopyToAsync(rawBuf).ConfigureAwait(continueOnCapturedContext: false);
            return await TryEncrypted(ctx, rawBuf.ToArray(), path);
        }

        Stream decryptedStream;
        using MemoryStream buffer = new();
        switch (encoding)
        {
            case "gzip":
                decryptedStream = new GZipStream(ctx.Request.Body, CompressionMode.Decompress);
                break;
            case "deflate":
                decryptedStream = new DeflateStream(ctx.Request.Body, CompressionMode.Decompress);
                break;
            case null:
            case "":
                decryptedStream = ctx.Request.Body;
                break;
            default:
                throw new Exception($"Unsupported content encoding \"{encoding}\"");
        }

        await decryptedStream.CopyToAsync(buffer, 81920).ConfigureAwait(continueOnCapturedContext: false);
        return new PacketDecryptResponse() { Contents = buffer.ToArray() };
    }

    static async Task<PacketDecryptResponse> TryEncrypted(HttpContext ctx, byte[] raw, string path)
    {
        CBorItem responseLen;
        int hdrB1, hdrB2;
        string decryptionToken = "";
        byte[] nonce = [];
        byte[] cipherBytes = [];
        string parseErr = "";
        GameClientInfo key;

        try
        {
            Stream stream = new MemoryStream(raw);
            responseLen = CBorReadItem(stream); // length of header (not incl. encrypted data)
            hdrB1 = stream.ReadByte(); // 0x83
            hdrB2 = stream.ReadByte(); // 0x01

            decryptionToken = CBorReadString(stream);
            nonce = CBorReadByteString(stream);

            MemoryStream encryptedBytes = new();
            stream.CopyTo(encryptedBytes);
            cipherBytes = encryptedBytes.ToArray();
        }
        catch (Exception ex)
        {
            parseErr = ex.Message;
            Diag.Save(ctx, raw, decryptionToken, nonce, cipherBytes, null, "parse-error: " + parseErr, null, [], [], []);
            Logging.WriteLine($"[DECF] {path} parse error: {parseErr}", LogType.Error);
            ctx.Request.Body = new MemoryStream([]);
            return new PacketDecryptResponse();
        }

        try
        {
            key = LobbyHandler.GetInfo(decryptionToken) ?? throw new BadHttpRequestException("Invalid decryption token");
        }
        catch (Exception ex)
        {
            Diag.Save(ctx, raw, decryptionToken, nonce, cipherBytes, null, "token-error: " + ex.Message, null, [], [], []);
            Logging.WriteLine($"[DECF] {path} invalid token (len {decryptionToken.Length}): {ex.Message}", LogType.Error);
            ctx.Request.Body = new MemoryStream([]);
            ctx.Response.StatusCode = 401;
            ctx.Response.ContentType = "application/problem+json";
            await ctx.Response.WriteAsync(
                "{\"type\":\"" + NetUtils.InvalidSessionErrorType + "\",\"title\":\"Invalid session token\",\"status\":401,\"detail\":\"The client auth token is not valid on this server. Please log in again.\",\"instance\":\"" + path + "\"}",
                System.Text.Encoding.UTF8);
            return new PacketDecryptResponse() { ResponseHandled = true };
        }

        // Recompute the libsodium crypto_kx box directly from the static server keypair and
        // the client public key carried inside the token. Comparing with the keys embedded
        // in the same token detects any round-trip corruption at the token boundary.
        byte[] rx = null, tx = null;
        string kxErr = "";
        try
        {
            var recomp = SodiumKeyExchange.CalculateServerSharedSecret(JsonDb.ServerPublicKey, JsonDb.ServerPrivateKey, [.. key.ClientPublicKey]);
            rx = recomp.ReadSharedSecret;
            tx = recomp.TransferSharedSecret;
        }
        catch (Exception ex) { kxErr = ex.Message; }

        bool embReadEqRecomp = rx != null && BytesEq(key.Keys.ReadSharedSecret, rx);
        bool embXferEqRecomp = tx != null && BytesEq(key.Keys.TransferSharedSecret, tx);

        // AAD candidates (the "StandardAd" form was byte-confirmed from an on-device capture)
        byte[] aadStd = StandardAd(decryptionToken);
        byte[] aadTwo = [0x82, 0x01];
        byte[] aadOne = [0x81, 0x01];
        byte[] aadNone = [];

        var cands = new List<(string name, byte[] key, byte[] aad)>();
        void Add(string n, byte[]? k, byte[] a)
        {
            if (k != null && k.Length == 32) cands.Add((n, k, a));
        }
        Add("embeddedRead+std", key.Keys.ReadSharedSecret, aadStd);
        Add("embeddedXfer+std", key.Keys.TransferSharedSecret, aadStd);
        Add("recompRx+std", rx, aadStd);
        Add("recompTx+std", tx, aadStd);
        Add("recompRx+two", rx, aadTwo);
        Add("recompTx+two", tx, aadTwo);
        Add("recompRx+one", rx, aadOne);
        Add("recompRx+none", rx, aadNone);

        string matched = "";
        byte[] plaintext = null;
        foreach (var (name, k, aad) in cands)
        {
            try
            {
                lock (CryptoLock)
                {
                    plaintext = SodiumSecretAeadXChaCha20Poly1305IETF.Decrypt(cipherBytes, nonce, k, [.. aad]);
                }
                matched = name;
                break;
            }
            catch { }
        }

        if (plaintext != null)
        {
            Logging.WriteLine($"[DECOK] {path} matched={matched} tokLen={decryptionToken.Length} userId={key.UserId} hdrLen={responseLen.FullValue} b1={hdrB1} b2={hdrB2} ctLen={cipherBytes.Length}", LogType.Info);

            MemoryStream ms = new(plaintext);
            /*int unkVal1 =*/ ms.ReadByte();
            /*int unkVal2 =*/ ms.ReadByte();
            /*ulong sequenceNumber =*/ ReadCborInteger(ms);
            int startPos = (int)ms.Position;

            byte[] contents = [.. plaintext.Skip(startPos)];
            if (contents.Length != 0 && contents[0] == 31)
            {
                using Stream csStream = new GZipStream(new MemoryStream(contents), CompressionMode.Decompress);
                using MemoryStream decoded = new();
                csStream.CopyTo(decoded);
                contents = decoded.ToArray();
            }

            Diag.Save(ctx, raw, decryptionToken, nonce, cipherBytes, matched, null, key, rx, tx, contents);
            ctx.Request.Body = new MemoryStream(contents);
            ctx.Items["UserID"] = key.UserId;
            // Retries of the same encrypted packet retain the nonce. Fresh requests get a new one.
            ctx.Items["AuthenticatedPacketNonce"] = Convert.ToHexString(nonce);
            return new PacketDecryptResponse() { Contents = contents, UserId = key.UserId, UsedAuthToken = decryptionToken };
        }

        Diag.Save(ctx, raw, decryptionToken, nonce, cipherBytes, null, "no-candidate-matched", key, rx, tx, null);
        Logging.WriteLine(
            $"[DECF] {path} AEAD failed for all candidates tokLen={decryptionToken.Length} hdrLen={responseLen.FullValue} b1={hdrB1} b2={hdrB2} nonceLen={nonce.Length} ctLen={cipherBytes.Length} userId={key.UserId} clPkLen={key.ClientPublicKey.Length} kxErr={kxErr} embRead==recomp={embReadEqRecomp} embXfer==recomp={embXferEqRecomp} tokPrefix={SafePrefix(decryptionToken)}",
            LogType.Error);

        // The client holds session keys that do not match any derivable server-side key, and
        // it never re-handshakes while its cached auth token keeps "working" (empty bodies /
        // tolerated 200s). Force it to drop the session: a 401 problem+json with the game's
        // client-alert type makes the game discard the login state and re-run the full
        // registration + auth/enterserver handshake, which re-keys both sides at once.
        ctx.Request.Body = new MemoryStream([]);
        ctx.Response.StatusCode = 401;
        ctx.Response.ContentType = "application/problem+json";
        ctx.Response.Headers["Cache-Control"] = "no-store";
        await ctx.Response.WriteAsync(
            "{\"type\":\"" + NetUtils.InvalidSessionErrorType + "\",\"title\":\"Session key mismatch\",\"status\":401,\"detail\":\"The client session key does not match the server session. Please log in again.\",\"instance\":\"" + path + "\"}",
            System.Text.Encoding.UTF8);
        return new PacketDecryptResponse() { UserId = key.UserId, UsedAuthToken = decryptionToken, ResponseHandled = true };
    }

    static string SafePrefix(string s) => string.IsNullOrEmpty(s) ? "-" : (s.Length <= 8 ? s : s[..8]);

    static bool BytesEq(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static byte[] StandardAd(string authToken)
    {
        MemoryStream a = new();
        a.WriteByte(0x82);
        a.WriteByte(0x01);
        byte[] authLen = BitConverter.GetBytes((ushort)authToken.Length);
        if (BitConverter.IsLittleEndian) authLen = [.. authLen.Reverse()];
        a.WriteByte(0x59);
        a.Write(authLen, 0, authLen.Length);
        a.Write(Encoding.UTF8.GetBytes(authToken));
        return a.ToArray();
    }

    public static ulong ReadCborInteger(Stream stream)
    {
        int initialByte = stream.ReadByte();
        if (initialByte == -1) throw new EndOfStreamException("Stream ended unexpectedly");

        int majorType = (initialByte >> 5) & 0x07;
        int additionalInfo = initialByte & 0x1F;

        ulong value;
        if (additionalInfo < 24)
        {
            value = (ulong)additionalInfo;
        }
        else if (additionalInfo == 24)
        {
            value = (ulong)stream.ReadByte();
        }
        else if (additionalInfo == 25)
        {
            Span<byte> buffer = stackalloc byte[2];
            if (stream.Read(buffer) != 2) throw new EndOfStreamException("Stream ended unexpectedly");
            value = BinaryPrimitives.ReadUInt16BigEndian(buffer);
        }
        else if (additionalInfo == 26)
        {
            Span<byte> buffer = stackalloc byte[4];
            if (stream.Read(buffer) != 4) throw new EndOfStreamException("Stream ended unexpectedly");
            value = BinaryPrimitives.ReadUInt32BigEndian(buffer);
        }
        else if (additionalInfo == 27)
        {
            Span<byte> buffer = stackalloc byte[8];
            if (stream.Read(buffer) != 8) throw new EndOfStreamException("Stream ended unexpectedly");
            value = BinaryPrimitives.ReadUInt64BigEndian(buffer);
        }
        else
        {
            throw new InvalidDataException("InvalId additional info for CBOR unsigned integer");
        }

        return value;
    }

    public static byte[] EncryptData(byte[] message, string authToken)
    {
        GameClientInfo key = LobbyHandler.GetInfo(authToken) ?? throw new BadHttpRequestException("InvalId decryption token");
        MemoryStream m = new();

        m.WriteByte(89); // cbor ushort

        int headerLen = 2 + 3 + authToken.Length + 2 + 24;
        byte[] headerLenBytes = BitConverter.GetBytes((ushort)headerLen);
        if (BitConverter.IsLittleEndian) headerLenBytes = [.. headerLenBytes.Reverse()];

        m.Write(headerLenBytes, 0, headerLenBytes.Length);

        // 2 bytes frame header (CBOR array of 3, marker)
        m.WriteByte(131);
        m.WriteByte(1);

        // write auth token len
        m.WriteByte(89); // cbor ushort
        byte[] authLenBytes = BitConverter.GetBytes((ushort)authToken.Length);
        if (BitConverter.IsLittleEndian) authLenBytes = [.. authLenBytes.Reverse()];
        m.Write(authLenBytes, 0, authLenBytes.Length);

        // write actual auth token
        byte[] authBytes = Encoding.UTF8.GetBytes(authToken);
        m.Write(authBytes, 0, authBytes.Length);

        // write nonce
        m.WriteByte(88); // cbor byte
        m.WriteByte(24); // nonce length

        // generate it
        byte[] nonce = new byte[24];
        new Random().NextBytes(nonce);

        // write nonce bytes
        m.Write(nonce, 0, nonce.Length);

        // get additional data
        byte[] additionalData = GenerateAdditionalData(authToken, true);

        // prep payload
        MemoryStream msm = new();
        msm.WriteByte(67);
        msm.WriteByte(129);

        msm.Write(message);

        byte[] encryptedBytes;
        lock (CryptoLock)
        {
            encryptedBytes = SodiumSecretAeadXChaCha20Poly1305IETF.Encrypt(msm.ToArray(), nonce, key.Keys.TransferSharedSecret, [.. additionalData]);
        }

        // write encrypted data
        m.Write(encryptedBytes);

        byte[] data = m.ToArray();
        //File.WriteAllBytes("our-encryption", data);

        // we are done
        return data;
    }

    private static byte[] GenerateAdditionalData(string authToken, bool encrypting)
    {
        // Generate "additional data" which consists of auth token and its length in CBOR.
        MemoryStream additionalData = new();
        additionalData.WriteByte((byte)(encrypting ? 129 : 130));
        additionalData.WriteByte(1);

        if (!encrypting)
        {
            byte[] authLen = BitConverter.GetBytes((ushort)authToken.Length);
            if (BitConverter.IsLittleEndian)
                authLen = [.. authLen.Reverse()];
            additionalData.WriteByte(89);
            additionalData.Write(authLen, 0, authLen.Length);

            byte[] authBytes = Encoding.UTF8.GetBytes(authToken);
            additionalData.Write(authBytes, 0, authBytes.Length);
        }

        return additionalData.ToArray();
    }

    private static string CBorReadString(Stream s)
    {
        CBorItem item = CBorReadItem(s);
        if (item.MajorType != 2)
        {
            throw new Exception("invalId string");
        }
        string resp = "";

        int len = item.FullValue;
        for (int i = 0; i < len; i++)
        {
            int b = s.ReadByte();
            if (b == -1) throw new EndOfStreamException();

            resp += (char)b;
        }

        return resp;
    }
    private static byte[] CBorReadByteString(Stream s)
    {
        CBorItem item = CBorReadItem(s);
        if (item.MajorType != 2)
        {
            throw new Exception("invalId string");
        }

        int len = item.FullValue;
        byte[] resp = new byte[len];

        for (int i = 0; i < len; i++)
        {
            int b = s.ReadByte();
            if (b == -1) throw new EndOfStreamException();

            resp[i] = (byte)b;
        }

        return resp;
    }
    private static CBorItem CBorReadItem(Stream s)
    {
        int b = s.ReadByte();
        if (b == -1) throw new EndOfStreamException("stream ended at CBOR item");
        int type = b & 0x1f;
        CBorItem res = new()
        {
            MajorType = (b >> 5) & 7
        };
        switch (type)
        {
            case 24:
                res.ByteValue = [(byte)s.ReadByte()];
                res.type = CBorItemType.Byte;
                res.FullValue = res.ByteValue[0];
                break;
            case 25:
                byte[] arr = new byte[2];
                ReadToBuff(s, arr);

                if (BitConverter.IsLittleEndian)
                    Array.Reverse(arr);

                res.ByteValue = arr;
                res.type = CBorItemType.UShort;
                res.UShortValue = BitConverter.ToUInt16(arr, 0);

                res.FullValue = res.UShortValue;
                break;
            default:
                break;
        }

        return res;
    }

    private static void ReadToBuff(Stream s, byte[] buf)
    {
        int i = 0;
        while (i != buf.Length)
        {
            if (i > buf.Length)
                throw new ArgumentOutOfRangeException(nameof(buf));
            int read = s.Read(buf, i, buf.Length - i);
            if (read == 0)
                break;
            i += read;
        }

        if (i < buf.Length)
        {
            throw new EndOfStreamException();
        }
    }
}
public class PacketDecryptResponse
{
    public ulong UserId;
    public string UsedAuthToken = "";
    public byte[] Contents = [];
    /// <summary>True when the decryption layer already answered the client (e.g. 401 kick).</summary>
    public bool ResponseHandled;
}
public class CBorItem
{
    public CBorItemType type;
    public byte[] ByteValue = [];
    public ushort UShortValue;
    public int MajorType;

    public int FullValue;
}
public enum CBorItemType
{
    Byte,
    UShort,
    ByteString,
}
