using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace Phantom.Server.Data;

/// <summary>
/// Copies the game's text tables (Locale_Character, Locale_Item, ...) from the PC client's patch
/// cache into cache/local-locale, so the admin tools can show real names instead of locale keys.
///
/// The client keeps them in %USERPROFILE%\AppData\LocalLow\Unity\com.shiftup.patch\*\raw\*.lsc as
/// "NKDB" containers: a header with its own AES key, then zlib-compressed segments, each encrypted
/// with AES-128 in OFB mode. Decrypted, every file is an SQLite database with one Locale_* table.
/// </summary>
public static class GameLocaleImporter
{
    /// <summary>The main story script tables are huge and hold no item or character names.</summary>
    private const long MaxSourceBytes = 20 * 1024 * 1024;
    private const long MaxDatabaseBytes = 96 * 1024 * 1024;

    public static string TargetDirectory => Path.Combine(AppContext.BaseDirectory, "cache", "local-locale");

    private static IEnumerable<string> SourceFiles()
    {
        // Shared folder of the official launcher (where GM Tools now points the game), then the
        // folder older Phantom versions used.
        string[] roots =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "NIKKE", "Unity", "com_proximabeta_NIKKE", "com.shiftup.patch"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData", "LocalLow", "Unity", "com.shiftup.patch"),
        ];
        foreach (string root in roots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (string packDir in Directory.EnumerateDirectories(root))
            {
                string raw = Path.Combine(packDir, "raw");
                if (!Directory.Exists(raw)) continue;
                foreach (string file in Directory.EnumerateFiles(raw, "*.lsc")) yield return file;
            }
        }
    }

    /// <summary>Imports new or updated tables. Returns how many were written.</summary>
    public static int Import()
    {
        int written = 0;
        Directory.CreateDirectory(TargetDirectory);
        // Remembers which client files were already looked at, so a restart decrypts nothing new.
        string seenPath = Path.Combine(TargetDirectory, ".imported-v2");
        var seen = File.Exists(seenPath)
            ? new HashSet<string>(File.ReadAllLines(seenPath))
            : new HashSet<string>();
        int before = seen.Count;
        foreach (string source in SourceFiles())
        {
            var info = new FileInfo(source);
            string stamp = $"{info.Name}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
            if (seen.Contains(stamp) || info.Length > MaxSourceBytes) continue;
            seen.Add(stamp);
            try
            {
                byte[]? database = Decrypt(File.ReadAllBytes(source));
                if (database == null || database.Length > MaxDatabaseBytes) continue;
                string? table = LocaleTableName(database);
                if (table == null) continue;

                string target = Path.Combine(TargetDirectory, table + ".lsc");
                if (File.Exists(target) && File.GetLastWriteTimeUtc(target) >= File.GetLastWriteTimeUtc(source))
                    continue;
                File.WriteAllBytes(target, database);
                File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
                written++;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Locale import skipped {Path.GetFileName(source)}: {ex.Message}");
            }
        }
        if (seen.Count != before) File.WriteAllLines(seenPath, seen);
        return written;
    }

    private static string? LocaleTableName(byte[] database)
    {
        string temp = Path.Combine(Path.GetTempPath(), $"phantom-locale-{Guid.NewGuid():N}.db");
        try
        {
            File.WriteAllBytes(temp, database);
            using var con = new SqliteConnection($"Data Source={temp};Mode=ReadOnly;Pooling=False");
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name LIKE 'Locale\\_%' ESCAPE '\\' LIMIT 1";
            return cmd.ExecuteScalar() as string;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Decrypts an NKDB container; null when the bytes are not one.</summary>
    public static byte[]? Decrypt(byte[] file)
    {
        if (file.Length < 32 || file[0] != (byte)'N' || file[1] != (byte)'K' || file[2] != (byte)'D' || file[3] != (byte)'B')
            return null;
        uint version = ReadUInt32BE(file, 4);
        if (version != 1) return null;
        byte[] key = file[8..24];
        uint segmentSize = ReadUInt32BE(file, 24);
        uint segmentCount = ReadUInt32BE(file, 28);

        // Segment offsets are big-endian, 5 bytes wide when the data could exceed 4 GiB.
        int width = (ulong)segmentSize * segmentCount > uint.MaxValue ? 5 : 4;
        long[] offsets = new long[segmentCount + 1];
        int pos = 32;
        for (int i = 0; i <= segmentCount; i++)
        {
            long value = 0;
            for (int b = 0; b < width; b++) value = (value << 8) | file[pos++];
            offsets[i] = value;
        }

        using var aes = Aes.Create();
        aes.Key = key;
        using var output = new MemoryStream();
        for (int i = 0; i < segmentCount; i++)
        {
            long start = offsets[i];
            int length = (int)(offsets[i + 1] - start);
            byte[] iv = new byte[16];
            BitConverter.GetBytes(i).CopyTo(iv, 0);
            BitConverter.GetBytes((int)start).CopyTo(iv, 4);
            byte[] plain = OfbTransform(aes, iv, file.AsSpan((int)start, length));
            using var zlib = new ZLibStream(new MemoryStream(plain), CompressionMode.Decompress);
            zlib.CopyTo(output);
        }
        return output.ToArray();
    }

    /// <summary>AES-OFB: XOR with the chain of AES encryptions of the IV (.NET has no OFB mode).</summary>
    private static byte[] OfbTransform(Aes aes, byte[] iv, ReadOnlySpan<byte> input)
    {
        byte[] result = new byte[input.Length];
        byte[] block = (byte[])iv.Clone();
        for (int offset = 0; offset < input.Length; offset += 16)
        {
            block = aes.EncryptEcb(block, PaddingMode.None);
            int n = Math.Min(16, input.Length - offset);
            for (int j = 0; j < n; j++) result[offset + j] = (byte)(input[offset + j] ^ block[j]);
        }
        return result;
    }

    private static uint ReadUInt32BE(byte[] data, int offset) =>
        (uint)(data[offset] << 24 | data[offset + 1] << 16 | data[offset + 2] << 8 | data[offset + 3]);
}
