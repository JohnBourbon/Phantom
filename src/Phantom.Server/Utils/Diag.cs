using Phantom.Server.LobbyServer;
using System.Text.Json;

namespace Phantom.Server.Utils;

/// <summary>
/// Diagnostic forensic capture for the NIKKE 153.6.10 AEAD investigation. Writes one
/// bounded JSON file per encrypted request (failures and successes) into
/// "&lt;basedir&gt;/forensics". Each dump holds the pristine request bytes, the parsed
/// CBOR fields, every key candidate available server-side and the outcome, so a failing
/// /$batch can be replayed and decrypted offline with exact key material.
/// </summary>
public static class Diag
{
    static int _seq;                     // monotonic sequence for capture ordering
    const int MaxFiles = 60;             // keep the directory bounded

    public static void Save(
        HttpContext ctx,
        byte[] raw,
        string token,
        byte[] nonce,
        byte[] ct,
        string? matched,
        string? note,
        GameClientInfo? key,
        byte[] recompRx,
        byte[] recompTx,
        byte[]? plaintext)
    {
        try
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "forensics");
            Directory.CreateDirectory(dir);

            long seq = Interlocked.Increment(ref _seq);
            string file = Path.Combine(dir, $"req-{seq:D9}-{(matched != null ? "ok" : "fail")}.json");

            var d = new Dump
            {
                seq = seq,
                time = DateTime.UtcNow.ToString("o"),
                path = ctx.Request.Path.ToString(),
                ok = matched != null,
                matched = matched,
                note = note,
                rawLen = raw.Length,
                ctLen = ct?.Length ?? 0,
                nonceLen = nonce?.Length ?? 0,
                tokLen = token?.Length ?? 0,
                tokPrefix = string.IsNullOrEmpty(token) ? "" : (token.Length <= 16 ? token : token[..16]),
                token = token ?? "",
                nonce = nonce ?? [],
                ct = ct ?? [],
                raw = raw,
                aadStd = token == null ? [] : PacketDecryptionDiagExt.StandardAdPublic(token),
                userId = key?.UserId ?? 0,
                clientPk = key?.ClientPublicKey ?? [],
                keyRead = key?.Keys?.ReadSharedSecret,
                keyXfer = key?.Keys?.TransferSharedSecret,
                recompRx = recompRx,
                recompTx = recompTx,
                embReadEqRecomp = key != null && recompRx != null && KeyEq(key.Keys.ReadSharedSecret, recompRx),
                embXferEqRecomp = key != null && recompTx != null && KeyEq(key.Keys.TransferSharedSecret, recompTx),
                plainLen = plaintext?.Length ?? 0,
                plain = plaintext,
            };

            // head of plaintext for quick eyeballing (batch requests are big)
            if (plaintext is { Length: > 0 })
            {
                int n = Math.Min(plaintext.Length, 512);
                d.plainHead = Convert.ToHexString(plaintext, 0, n);
            }

            string json = JsonSerializer.Serialize(d);
            // write to temp then rename: concurrent readers can never see a partial file
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, file, overwrite: true);

            EnforceCap(dir);
        }
        catch (Exception ex)
        {
            Logging.WriteLine($"[DIAG] forensic save failed: {ex.Message}", LogType.Warning);
        }
    }

    static void EnforceCap(string dir)
    {
        try
        {
            var files = Directory.GetFiles(dir, "req-*.json");
            if (files.Length <= MaxFiles) return;
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length - MaxFiles; i++)
            {
                try { File.Delete(files[i]); } catch { }
            }
        }
        catch { }
    }

    static bool KeyEq(byte[]? a, byte[]? b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    public class Dump
    {
        public long seq { get; set; }
        public string time { get; set; } = "";
        public string path { get; set; } = "";
        public bool ok { get; set; }
        public string? matched { get; set; }
        public string? note { get; set; }
        public int rawLen { get; set; }
        public int ctLen { get; set; }
        public int nonceLen { get; set; }
        public int tokLen { get; set; }
        public string tokPrefix { get; set; } = "";
        public string token { get; set; } = "";
        public byte[] nonce { get; set; } = [];
        public byte[] ct { get; set; } = [];
        public byte[] raw { get; set; } = [];
        public byte[] aadStd { get; set; } = [];
        public ulong userId { get; set; }
        public byte[] clientPk { get; set; } = [];
        public byte[]? keyRead { get; set; }
        public byte[]? keyXfer { get; set; }
        public byte[]? recompRx { get; set; }
        public byte[]? recompTx { get; set; }
        public bool embReadEqRecomp { get; set; }
        public bool embXferEqRecomp { get; set; }
        public int plainLen { get; set; }
        public byte[]? plain { get; set; }
        public string? plainHead { get; set; }
    }
}

public static class PacketDecryptionDiagExt
{
    /// <summary>Public passthrough so Diag can embed the standard AAD in the dump.</summary>
    public static byte[] StandardAdPublic(string authToken)
    {
        MemoryStream m = new();
        m.WriteByte(0x82);
        m.WriteByte(0x01);
        byte[] authLen = BitConverter.GetBytes((ushort)authToken.Length);
        if (BitConverter.IsLittleEndian) authLen = [.. authLen.Reverse()];
        m.WriteByte(0x59);
        m.Write(authLen, 0, authLen.Length);
        m.Write(System.Text.Encoding.UTF8.GetBytes(authToken));
        return m.ToArray();
    }
}
