using System.Text;
using System.Text.Json;

namespace Phantom.Server.Utils;

/// <summary>
/// Keeps a local copy of the few files the PC client always asks the CDN for while it starts
/// (the version list and the catalogs of every resource pack), so NIKKE can start with no
/// internet connection. They are fetched while there is a connection and served from the cache
/// afterwards. The resources themselves are already in the game's own folder.
///
/// CDN layout, below ResourceBaseURL:
///   pck/latest-{data pack version}.txt     lines like "core:154.8.b19,589048" or "dp:8a003e2,589138"
///   pck/{pack}/{id}/catalog.ndb            and catalog.ndb.nds, its signature
/// </summary>
public static class OfflineResources
{
    /// <summary>The client next to this server: the PC game on Windows, the Android one in Termux.</summary>
    private static string Platform => OperatingSystem.IsWindows() ? "StandaloneWindows64" : "Android";
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static string StatusPath => Program.GetCachePathForPath("offline-status.json");
    private static string VersionPath => Program.GetCachePathForPath("offline-version.txt");

    public sealed record Status(bool Ready, string Version, string[] Missing);

    /// <summary>Remembers the version a client asked for and prepares it in the background.</summary>
    public static void OnClientVersion(string version)
    {
        if (!IsVersion(version)) return;
        _ = Task.Run(async () =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(VersionPath)!);
                if (FindInstalledVersion() == null) await File.WriteAllTextAsync(VersionPath, version);
                await PrepareAsync(version);
            }
            catch (Exception ex)
            {
                Logging.WriteLine("Offline resources: " + ex.Message, LogType.Warning);
            }
        });
    }

    /// <summary>
    /// Prepares the version of the game installed on this PC. On a phone the version is the one
    /// NIKKE asked for the last time it opened with internet.
    /// </summary>
    public static async Task PrepareInstalledAsync()
    {
        try
        {
            string? version = FindInstalledVersion();
            if (version == null && File.Exists(VersionPath)) version = (await File.ReadAllTextAsync(VersionPath)).Trim();
            if (version == null || !IsVersion(version))
            {
                WriteStatus(new Status(false, "", ["NIKKE"]));
                return;
            }
            Status status = await PrepareAsync(version);
            Console.WriteLine(status.Ready
                ? $"Offline mode ready (game data {status.Version})."
                : $"Offline mode not ready, missing: {string.Join(", ", status.Missing)}");
        }
        catch (Exception ex)
        {
            Console.WriteLine("Offline resources: " + ex.Message);
        }
    }

    /// <summary>Version of the PC game installed next to this server, like "154.8.6"; null if there is none.</summary>
    public static string? InstalledGameVersion()
    {
        FindInstalledVersion();
        return installedGame;
    }
    private static string? installedGame;

    public static async Task<Status> PrepareAsync(string version)
    {
        await Gate.WaitAsync();
        try
        {
            string root = GameConfig.Root.ResourceBaseURL.Replace("{Platform}", Platform).TrimEnd('/') + "/pck/";
            List<string> missing = [];
            string listName = $"latest-{version}.txt";
            string? list = await AssetDownloadUtil.DownloadOrGetFileAsync(root + listName, CancellationToken.None);
            if (list == null) missing.Add(listName);
            else
            {
                string[] files = CatalogFiles(await File.ReadAllTextAsync(list)).ToArray();
                if (files.Length == 0) missing.Add(listName);
                foreach (string file in files)
                {
                    if (await AssetDownloadUtil.DownloadOrGetFileAsync(root + file, CancellationToken.None) == null)
                        missing.Add(file);
                }
            }
            if (await AssetDownloadUtil.DownloadOrGetFileAsync(GameConfig.Root.StaticDataMpk.Url, CancellationToken.None) == null)
                missing.Add("StaticData.pack");

            Status status = new(missing.Count == 0, version, [.. missing]);
            WriteStatus(status);
            return status;
        }
        finally
        {
            Gate.Release();
        }
    }

    public static IEnumerable<string> CatalogFiles(string versionList)
    {
        foreach (string raw in versionList.Split('\n'))
        {
            string line = raw.Trim();
            int colon = line.IndexOf(':'), comma = line.IndexOf(',');
            if (colon <= 0 || comma <= colon + 1) continue;
            string folder = line[..colon] + "/" + line[(colon + 1)..comma];
            if (folder.Contains("..") || folder.Contains('\\')) continue;
            yield return folder + "/catalog.ndb";
            yield return folder + "/catalog.ndb.nds";
        }
    }

    private static bool IsVersion(string? version) =>
        !string.IsNullOrEmpty(version) && version.Length < 10 && version.All(char.IsAsciiDigit);

    private static void WriteStatus(Status status)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatusPath)!);
        File.WriteAllText(StatusPath, JsonSerializer.Serialize(status));
    }

    /// <summary>
    /// Reads the data pack version from the installed client. It is stored in resources.assets in
    /// the "NKVersion" object, right after its name: major, minor, revision, data pack version.
    /// </summary>
    private static string? FindInstalledVersion()
    {
        string?[] roots =
        [
            Environment.GetEnvironmentVariable("PHANTOM_GAME_ROOT"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NIKKE"),
        ];
        foreach (string? root in roots)
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            string file = Path.Combine(root, "NIKKE", "game", "nikke_Data", "resources.assets");
            if (!File.Exists(file)) continue;
            try
            {
                using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                string? version = ReadDataPackVersion(stream);
                if (version != null) return version;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    private static string? ReadDataPackVersion(Stream stream)
    {
        byte[] name = [9, 0, 0, 0, .. Encoding.ASCII.GetBytes("NKVersion"), 0, 0, 0];
        int need = name.Length + 16;
        byte[] buffer = new byte[4 * 1024 * 1024];
        int kept = 0, read;
        while ((read = stream.Read(buffer, kept, buffer.Length - kept)) > 0)
        {
            int length = kept + read;
            int from = 0;
            while (true)
            {
                int at = buffer.AsSpan(from, length - from).IndexOf(name);
                if (at < 0 || from + at + need > length) break;
                int p = from + at + name.Length;
                int major = BitConverter.ToInt32(buffer, p);
                int minor = BitConverter.ToInt32(buffer, p + 4);
                int pack = BitConverter.ToInt32(buffer, p + 12);
                if (major is > 0 and < 10000 && minor is >= 0 and < 1000 && pack is > 0 and < 10_000_000)
                {
                    installedGame = $"{major}.{minor}.{BitConverter.ToInt32(buffer, p + 8)}";
                    return pack.ToString();
                }
                from += at + 1;
            }
            kept = Math.Min(need, length);
            Buffer.BlockCopy(buffer, length - kept, buffer, 0, kept);
        }
        return null;
    }
}
