using System.Reflection;
using Newtonsoft.Json;
using Phantom.Server.Data;

namespace Phantom.Server.Utils;

/// <summary>
/// Follows the game's updates. The data of each game version (gameconfig.json) is published in
/// Phantom's repository; the server looks there when it starts and every hour.
///
/// Data for the version already in use (new banners, events) is installed once nobody is playing.
/// Data for another version of the game waits until a client with that version connects, because an
/// older client cannot load it. If the new data cannot be read, the current data stays in use.
/// </summary>
public static class GameDataUpdate
{
    private const string DefaultSource =
        "https://raw.githubusercontent.com/jhon1466/Phantom/main/src/Phantom.Server/gameconfig.json";
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);
    private static readonly TimeSpan IdleBeforeInstall = TimeSpan.FromMinutes(10);

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HashSet<string> Rejected = [];
    private static long lastActivity = -(long)IdleBeforeInstall.TotalMilliseconds;
    private static long lastClientCheck = -(long)IdleBeforeInstall.TotalMilliseconds;
    private static GameConfigRoot? pending;

    /// <summary>Version of the game that new data is waiting for; empty when there is none.</summary>
    public static string PendingVersion => pending?.TargetVersion ?? "";

    /// <summary>Called for every request of the game.</summary>
    public static void OnActivity() => Interlocked.Exchange(ref lastActivity, Environment.TickCount64);

    public static void Start() => _ = Task.Run(async () =>
    {
        long nextCheck = 0;
        while (true)
        {
            try
            {
                if (Environment.TickCount64 >= nextCheck)
                {
                    nextCheck = Environment.TickCount64 + (long)CheckEvery.TotalMilliseconds;
                    await CheckAsync();
                }
                GameConfigRoot? next = pending;
                bool idle = Environment.TickCount64 - Interlocked.Read(ref lastActivity) >= IdleBeforeInstall.TotalMilliseconds;
                if (next != null && idle &&
                    (next.TargetVersion == GameConfig.Root.TargetVersion || next.TargetVersion == OfflineResources.InstalledGameVersion()))
                    await InstallAsync();
            }
            catch (Exception ex)
            {
                Logging.WriteLine("Game update check: " + ex.Message, LogType.Warning);
            }
            await Task.Delay(TimeSpan.FromMinutes(1));
        }
    });

    /// <summary>Looks for newer data. Returns null when the source could not be read.</summary>
    public static async Task<bool?> CheckAsync()
    {
        string source = Environment.GetEnvironmentVariable("PHANTOM_GAME_CONFIG_URL") is { Length: > 0 } url ? url : DefaultSource;
        GameConfigRoot? found;
        try
        {
            found = JsonConvert.DeserializeObject<GameConfigRoot>(await Client.GetStringAsync(source));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Normal while playing without internet.
            Logging.WriteLine("Could not check for new game data: " + ex.Message, LogType.Debug);
            return null;
        }

        await UpdateLauncherVersionAsync(source);

        if (found == null || !IsUsable(found) || !IsNewer(found, GameConfig.Root) || Rejected.Contains(found.StaticDataMpk.Version))
        {
            pending = null;
            return false;
        }
        if (pending?.StaticDataMpk.Version != found.StaticDataMpk.Version)
        {
            Console.WriteLine(found.TargetVersion == GameConfig.Root.TargetVersion
                ? $"New game data found ({found.StaticDataMpk.Version}); it is installed when nobody is playing."
                : $"New game version {found.TargetVersion} found; its data is installed when a game with that version connects.");
        }
        pending = found;
        return true;
    }

    /// <summary>
    /// The PC launcher asks this server which version of the game to install (gameversion.json), so it
    /// has to be told about the new one; the game files come from the game's own CDN.
    /// </summary>
    private static async Task UpdateLauncherVersionAsync(string configSource)
    {
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gameversion.json");
            string found = await Client.GetStringAsync(new Uri(new Uri(configSource), "gameversion.json"));
            string? version = LauncherVersion(found);
            if (version == null || !IsLater(version, LauncherVersion(await File.ReadAllTextAsync(path)) ?? "")) return;
            await File.WriteAllTextAsync(path + ".new", found);
            File.Move(path + ".new", path, true);
            Console.WriteLine($"The launcher can now install game version {version}.");
        }
        catch (Exception ex)
        {
            Logging.WriteLine("Could not update the launcher's game version: " + ex.Message, LogType.Warning);
        }
    }

    /// <summary>"NIKKE.PC_Offcial_GL_154.8.6" is 154.8.6. Null when a file would not come from the game's CDN.</summary>
    private static string? LauncherVersion(string json)
    {
        var info = Newtonsoft.Json.Linq.JObject.Parse(json)["version_info"];
        string? repos = (string?)info?["cos_repo_files"], name = (string?)info?["version_name"];
        if (repos == null || name == null) return null;
        bool fromCdn = Newtonsoft.Json.Linq.JArray.Parse(repos)
            .All(repo => ((string?)repo["cdn_root"])?.StartsWith("https://cloud.nikke-kr.com/", StringComparison.Ordinal) == true);
        // The launcher runs what it downloads: no address in the file may point anywhere else.
        fromCdn &= !System.Text.RegularExpressions.Regex.IsMatch(json.Replace("\\", ""), @"https?://(?!cloud\.nikke-kr\.com[/""])");
        return fromCdn ? name[(name.LastIndexOf('_') + 1)..] : null;
    }

    /// <summary>True when there is a newer version of the game than the one the client has.</summary>
    public static bool HasNewerThan(string version) => pending is { } next && IsLater(next.TargetVersion, version);

    /// <summary>A client reports its version while it starts, before it asks for the game data.</summary>
    public static async Task OnClientVersionAsync(string version)
    {
        if (version == GameConfig.Root.TargetVersion || !IsLater(version, GameConfig.Root.TargetVersion)) return;
        if (pending?.TargetVersion != version &&
            Environment.TickCount64 - Interlocked.Read(ref lastClientCheck) >= 60_000)
        {
            Interlocked.Exchange(ref lastClientCheck, Environment.TickCount64);
            await CheckAsync();
        }
        if (pending?.TargetVersion == version) await InstallAsync();
        else Logging.Warn($"The game is version {version} but there is no data for it yet; this server has {GameConfig.Root.TargetVersion}.");
    }

    /// <summary>Waits while new data is being installed, so a client never gets half of each version.</summary>
    public static async Task WaitUntilReadyAsync()
    {
        await Gate.WaitAsync();
        Gate.Release();
    }

    /// <summary>Installs the data found by the last check. Returns an error, or null when it went well.</summary>
    public static async Task<string?> InstallAsync()
    {
        await Gate.WaitAsync();
        try
        {
            GameConfigRoot? next = pending;
            if (next == null) return null;
            GameConfigRoot root = GameConfig.Root;
            GameData? before = GameData.Instance;
            var old = (root.StaticDataMpk, root.ResourceBaseURL, root.GameMinVer, root.GameMaxVer, root.TargetVersion);
            try
            {
                Console.WriteLine($"Installing game data {next.TargetVersion} ({next.StaticDataMpk.Version})...");
                GameData data = await GameData.BuildAsync(next.StaticDataMpk);
                if (before != null && LostTables(before, data) is { Count: > 0 } lost)
                    throw new InvalidDataException("this version of Phantom cannot read: " + string.Join(", ", lost));

                root.StaticDataMpk = next.StaticDataMpk;
                root.ResourceBaseURL = next.ResourceBaseURL;
                root.GameMinVer = next.GameMinVer;
                root.GameMaxVer = next.GameMaxVer;
                root.TargetVersion = next.TargetVersion;
                GameConfig.Save();
                GameData.Use(data);
                pending = null;
            }
            catch (Exception ex)
            {
                (root.StaticDataMpk, root.ResourceBaseURL, root.GameMinVer, root.GameMaxVer, root.TargetVersion) = old;
                // No connection is worth another try later; data that cannot be read is not.
                if (ex is not HttpRequestException and not TaskCanceledException and not FileNotFoundException and not IOException
                    || ex is InvalidDataException)
                {
                    Rejected.Add(next.StaticDataMpk.Version);
                    pending = null;
                }
                Logging.WriteLine($"Game data {next.StaticDataMpk.Version} was not installed, the current data stays in use: {ex.Message}", LogType.Error);
                return ex.Message;
            }
            Console.WriteLine($"Game data {root.TargetVersion} ({root.StaticDataMpk.Version}) installed.");
        }
        finally
        {
            Gate.Release();
        }
        _ = Task.Run(OfflineResources.PrepareInstalledAsync);
        return null;
    }

    private static bool IsUsable(GameConfigRoot config) =>
        config.StaticDataMpk.Url.StartsWith("https://cloud.nikke-kr.com/", StringComparison.Ordinal) &&
        config.ResourceBaseURL.StartsWith("https://cloud.nikke-kr.com/", StringComparison.Ordinal) &&
        config.StaticDataMpk.Salt1.Length > 0 && config.StaticDataMpk.Salt2.Length > 0 &&
        Version.TryParse(config.TargetVersion, out _);

    private static bool IsNewer(GameConfigRoot found, GameConfigRoot current)
    {
        if (found.TargetVersion != current.TargetVersion) return IsLater(found.TargetVersion, current.TargetVersion);
        return BuildNumber(found.StaticDataMpk.Version) > BuildNumber(current.StaticDataMpk.Version);
    }

    private static bool IsLater(string version, string than) =>
        Version.TryParse(version, out Version? a) && (!Version.TryParse(than, out Version? b) || a > b);

    /// <summary>"data/qa-261203-12b/588579" is build 588579.</summary>
    private static int BuildNumber(string version) =>
        int.TryParse(version[(version.LastIndexOf('/') + 1)..], out int build) ? build : 0;

    /// <summary>Tables that had records and are now empty: their format changed.</summary>
    private static List<string> LostTables(GameData before, GameData after)
    {
        List<string> lost = [];
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (System.Reflection.FieldInfo field in typeof(GameData).GetFields(flags))
        {
            if (field.GetValue(before) is System.Collections.IDictionary { Count: > 0 } &&
                field.GetValue(after) is not System.Collections.IDictionary { Count: > 0 })
                lost.Add(field.Name);
        }
        return lost;
    }
}
