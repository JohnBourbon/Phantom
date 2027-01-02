using Microsoft.EntityFrameworkCore;
using Phantom.Server.Models;
using Phantom.Server.Data;
using Phantom.Server.Utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Paseto;
using Paseto.Builder;

namespace Phantom.Server.Database;

internal partial class JsonDb
{
    public static CoreInfo Instance { get; internal set; }

    // Note: change this in sodium
    public static byte[] ServerPrivateKey = Convert.FromBase64String("FSUY8Ohd942n5LWAfxn6slK3YGwc8OqmyJoJup9nNos=");
    public static byte[] ServerPublicKey = Convert.FromBase64String("04hFDd1e/BOEF2h4b0MdkX2h6W5REeqyW+0r9+eSeh0=");

    private const string CoreStateKey = "core";
    private static readonly JsonSerializerSettings SaveReadSettings = new()
    {
        ContractResolver = new SaveReadContractResolver()
    };

    private sealed class SaveReadContractResolver : DefaultContractResolver
    {
        protected override JsonProperty CreateProperty(System.Reflection.MemberInfo member, MemberSerialization memberSerialization)
        {
            var property = base.CreateProperty(member, memberSerialization);
            // Shared-ticket saves can contain null for the former separate balance.
            if (member.DeclaringType == typeof(InterceptionAttemptState) &&
                member.Name == nameof(InterceptionAttemptState.AnomalousTickets))
                property.NullValueHandling = NullValueHandling.Ignore;

            return property;
        }
    }
    private static readonly object SaveLock = new();
    // Last JSON written per user / for the core state, so Save() only writes what changed.
    private static readonly Dictionary<ulong, string> SavedUserJson = [];
    private static string SavedCoreJson = "";

    private static string LegacyJsonPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "db.json");

    static JsonDb()
    {
        Instance = LoadFromDatabase();

        if (Instance.DbVersion != 5)
        {
            Logging.Warn("!!!WARNING!!!");
            Logging.Warn("Database version is extremely out of date.");
        }

        if (Instance.LauncherTokenKey.Length == 0)
        {
            Console.WriteLine("Launcher token key is null, generating new key");

            var pasetoKey = new PasetoBuilder().Use(ProtocolVersion.V4, Purpose.Local)
                         .GenerateSymmetricKey();
            Instance.LauncherTokenKey = pasetoKey.Key.ToArray();
        }
        if (Instance.EncryptionTokenKey.Length == 0)
        {
            Console.WriteLine("EncryptionTokenKey is null, generating new key");

            var pasetoKey = new PasetoBuilder().Use(ProtocolVersion.V4, Purpose.Local)
                         .GenerateSymmetricKey();
            Instance.EncryptionTokenKey = pasetoKey.Key.ToArray();
        }

        Save();

        Logging.SetOutputLevel(Instance.LogLevel);

        ValidateDb();
        Console.WriteLine("JsonDb: Loaded");
    }

    /// <summary>
    /// Loads the game data from the database. On the first run after the switch from db.json,
    /// imports db.json into the database and renames it so it is not used again.
    /// </summary>
    private static CoreInfo LoadFromDatabase()
    {
        using var context = GameContext.CreateNew();
        context.Database.Migrate();

        var core = context.ServerState.AsNoTracking().FirstOrDefault(x => x.Key == CoreStateKey);
        if (core == null)
            return ImportLegacyJson(context);

        var info = JsonConvert.DeserializeObject<CoreInfo>(core.Value) ?? new CoreInfo();
        info.Users = [];
        foreach (var row in context.UserGameData.AsNoTracking().AsEnumerable().OrderBy(x => x.UserId))
        {
            var user = JsonConvert.DeserializeObject<User>(row.Data, SaveReadSettings);
            if (user == null)
            {
                Logging.Warn($"Could not read the game save of user {row.UserId}; skipping it.");
                continue;
            }
            user.ID = row.UserId;
            info.Users.Add(user);
            SavedUserJson[row.UserId] = row.Data;
        }
        SavedCoreJson = core.Value;
        return info;
    }

    private static CoreInfo ImportLegacyJson(GameContext context)
    {
        if (!File.Exists(LegacyJsonPath))
        {
            Console.WriteLine("users: no saved data found, starting with default data");
            return new CoreInfo();
        }

        var text = File.ReadAllText(LegacyJsonPath);
        if (text.Contains("Char_Premium_Ticket"))
        {
            text = text.Replace("Char_Premium_Ticket", "CharPremiumTicket");
            text = text.Replace("Char_Customize_Ticket", "CharCustomizeTicket");
            text = text.Replace("Char_Select_01_Ticket", "CharSelect01Ticket");
            text = text.Replace("Char_Select_02_Ticket", "CharSelect02Ticket");
        }

        var info = JsonConvert.DeserializeObject<CoreInfo>(text, SaveReadSettings)
            ?? throw new Exception("Failed to read db.json");

        Logging.WriteLine($"Moving db.json ({info.Users.Count} users) into the database...");
        WriteChanges(context, info);

        string renamed = LegacyJsonPath + ".migrated-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        File.Move(LegacyJsonPath, renamed);
        Logging.WriteLine($"db.json moved into the database; the old file was kept as {Path.GetFileName(renamed)}");
        return info;
    }

    public static void Reload()
    {
        lock (SaveLock)
        {
            SavedUserJson.Clear();
            SavedCoreJson = "";
            Instance = LoadFromDatabase();
        }
        Console.WriteLine("Database reload complete.");
    }

    private static void ValidateDb()
    {
        foreach (var user in Instance.Users)
        {
            // check if character level is valid
            foreach (var c in user.Characters)
            {
                if (c.Level > 1000)
                {
                    Console.WriteLine($"Warning: Character level for character {c.Tid} cannot be above 1000, setting to 1000");
                    c.Level = 1000;
                }
            }

            // upgrade the gacha pull counters if using older system
            // Since we can't know what banners they pulled, we'll assume standard.
            // If user.GachaTutorialPlayCount is still 0, the user has not gone through the tutorial yet.
            try
            {
                if (user.GachaBannerMaxPulls.Count == 0 && user.GachaTutorialPlayCount > 0)
                {
                    // The old counting system would have recorded only 1 pull for the tutorial banner. The new system records 10.
                    int tutoPulls = 10;
                    int premiumPulls = Math.Max(user.GachaTutorialPlayCount - 1, 0);

                    // Fix tutorial
                    var tutorialID = 3;

                    if (user.GachaBannerMaxPulls.ContainsKey(tutorialID))
                        user.GachaBannerMaxPulls[tutorialID] = user.GachaBannerMaxPulls[tutorialID] + tutoPulls;
                    else
                        user.GachaBannerMaxPulls.Add(tutorialID, tutoPulls);

                    // Fix premium pulls
                    var premiumID = 1;

                    if (user.GachaBannerMaxPulls.ContainsKey(premiumID))
                        user.GachaBannerMaxPulls[premiumID] = user.GachaBannerMaxPulls[premiumID] + premiumPulls;
                    else
                        user.GachaBannerMaxPulls.Add(premiumID, premiumPulls);

                }
            }
            catch
            {
                Console.WriteLine($"Warning: Could not upgrade the gacha counters for user ID {user.ID}");
            }

        }
    }

    public static User? GetUser(ulong id)
    {
        return Instance.Users.Where(x => x.ID == id).FirstOrDefault();
    }

    public static RankData GetRank()
    {
        return Instance.RankDatas;
    }

    /// <summary>
    /// Saves the game data to the database. Only the players (and server values) that changed
    /// since the last save are written, all in one transaction.
    /// </summary>
    public static void Save()
    {
        if (Instance == null) return;
        lock (SaveLock)
        {
            using var context = GameContext.CreateNew();
            WriteChanges(context, Instance);
        }
    }

    internal static void SaveCoopRankingPlacements(IReadOnlyList<(CoopWeeklyScore Score, CoopWeeklyPlacement Placement)> placements)
    {
        lock (SaveLock)
        {
            foreach (var (score, placement) in placements)
                score.Placement = placement;

            try
            {
                using var context = GameContext.CreateNew();
                WriteChanges(context, Instance);
            }
            catch
            {
                foreach (var (score, _) in placements)
                    score.Placement = null;
                throw;
            }
        }
    }

    internal static void SaveCoopRankingMail(User user, CoopWeeklyScore score, NetUserMailData mail)
    {
        lock (user)
        lock (SaveLock)
        {
            if (score.RewardMailed)
                return;

            do { mail.Msn = User.GenerateMsn(); } while (user.MailDatas.ContainsKey(mail.Msn));
            long previousBadgeSeq = user.LastBadgeSeq;
            user.MailDatas.Add(mail.Msn, mail);
            var badge = user.AddBadge(BadgeContents.Mailbox, mail.Msn.ToString());
            score.RewardMailed = true;
            try
            {
                using var context = GameContext.CreateNew();
                string json = JsonConvert.SerializeObject(user);
                WriteUserGameData(context, user.ID, json, DateTime.UtcNow);
                context.SaveChanges();
                SavedUserJson[user.ID] = json;
            }
            catch
            {
                score.RewardMailed = false;
                user.MailDatas.Remove(mail.Msn);
                user.Badges.Remove(badge);
                user.LastBadgeSeq = previousBadgeSeq;
                throw;
            }
        }
    }

    internal static ResSetNicknameByItem RenameWithItem(GameContext context, User user, string nickname)
    {
        lock (user)
        lock (SaveLock)
        {
            var account = context.Users.Find(user.ID);
            var failure = new ResSetNicknameByItem
            {
                Result = SetNicknameResult.Inappropriate,
                Nickname = account?.Nickname ?? ""
            };
            if (account == null || string.IsNullOrWhiteSpace(nickname))
                return failure;

            var materials = GameData.Instance.itemMaterialTable;
            var item = user.Items.FirstOrDefault(item => item.Count > 0 &&
                materials.TryGetValue(item.ItemType, out var material) &&
                material.ItemSubType == ItemSubType.SetNickNameMaterial);
            if (item == null)
                return failure;

            var previousNickname = account.Nickname;
            account.Nickname = nickname;
            item.Count--;
            try
            {
                WriteChanges(context, Instance);
            }
            catch
            {
                item.Count++;
                account.Nickname = previousNickname;
                throw;
            }

            return new ResSetNicknameByItem
            {
                Result = SetNicknameResult.Okay,
                Nickname = nickname,
                Item = NetUtils.ToNet(item)
            };
        }
    }

    // Serialize friend changes with regular saves and commit the balance and mission
    // triggers in the same SQLite transaction as the relationship and gift state.
    internal static T ReadFriends<T>(Func<GameContext, T> read)
    {
        lock (SaveLock)
        {
            using var context = GameContext.CreateNew();
            return read(context);
        }
    }

    internal static void SaveFriends(GameContext context, FriendState state, User user, int points)
    {
        var previousState = Instance.Friends;
        var hadBalance = user.Currency.TryGetValue(CurrencyType.FriendshipPoint, out var previousBalance);
        Instance.Friends = state;
        try
        {
            if (points > 0)
                user.Currency[CurrencyType.FriendshipPoint] = checked(previousBalance + points);
            WriteChanges(context, Instance);
        }
        catch
        {
            Instance.Friends = previousState;
            if (points > 0)
            {
                if (hadBalance)
                    user.Currency[CurrencyType.FriendshipPoint] = previousBalance;
                else
                    user.Currency.Remove(CurrencyType.FriendshipPoint);
            }
            throw;
        }
    }

    internal static void SaveInterception(User user, InterceptionAttemptState attempts, int sharedTickets,
        User? rewardInventory = null, TriggerModelNew[]? triggers = null,
        InterceptionClearHistory[]? history = null)
    {
        lock (SaveLock)
        {
            using var context = GameContext.CreateNew();
            var previousAttempts = user.ResetableData.InterceptionAttempts;
            var previousTickets = user.ResetableData.InterceptionTickets;
            var previousItems = user.Items;
            var previousCurrency = user.Currency;
            var previousHistory = user.InterceptionHistory;
            user.ResetableData.InterceptionAttempts = attempts;
            user.ResetableData.InterceptionTickets = sharedTickets;
            if (history is not null)
                user.InterceptionHistory = history;
            if (rewardInventory is not null)
            {
                user.Items = rewardInventory.Items;
                user.Currency = rewardInventory.Currency;
            }
            try
            {
                if (triggers is not null)
                    context.Triggers.AddRange(triggers);
                WriteChanges(context, Instance);
            }
            catch
            {
                user.ResetableData.InterceptionAttempts = previousAttempts;
                user.ResetableData.InterceptionTickets = previousTickets;
                user.Items = previousItems;
                user.Currency = previousCurrency;
                user.InterceptionHistory = previousHistory;
                throw;
            }
        }
    }

    internal static void SaveGuildState(GameContext context) => WriteChanges(context, Instance);

    private static void WriteChanges(GameContext context, CoreInfo info)
    {
        var now = DateTime.UtcNow;

        // Server-wide values: everything except the users.
        var users = info.Users;
        info.Users = [];
        string coreJson;
        try
        {
            coreJson = JsonConvert.SerializeObject(info);
        }
        finally
        {
            info.Users = users;
        }

        if (coreJson != SavedCoreJson)
        {
            var row = context.ServerState.Find(CoreStateKey);
            if (row == null)
                context.ServerState.Add(new ServerStateEntry { Key = CoreStateKey, Value = coreJson, UpdatedAt = now });
            else
            {
                row.Value = coreJson;
                row.UpdatedAt = now;
            }
        }

        var written = new Dictionary<ulong, string>();
        foreach (var user in users.ToList())
        {
            string json = JsonConvert.SerializeObject(user);
            if (SavedUserJson.TryGetValue(user.ID, out var previous) && previous == json)
                continue;

            WriteUserGameData(context, user.ID, json, now);
            written[user.ID] = json;
        }

        // Players removed from the list (account deleted) are removed from the database too.
        var current = users.Select(x => x.ID).ToHashSet();
        var removed = SavedUserJson.Keys.Where(id => !current.Contains(id)).ToList();
        foreach (var id in removed)
        {
            var row = context.UserGameData.Find(id);
            if (row != null) context.UserGameData.Remove(row);
        }

        if (coreJson == SavedCoreJson && written.Count == 0 && removed.Count == 0 &&
            !context.ChangeTracker.HasChanges())
            return;

        context.SaveChanges();

        SavedCoreJson = coreJson;
        foreach (var (id, json) in written) SavedUserJson[id] = json;
        foreach (var id in removed) SavedUserJson.Remove(id);
    }

    private static void WriteUserGameData(GameContext context, ulong userId, string json, DateTime now)
    {
        var row = context.UserGameData.Find(userId);
        if (row == null)
            context.UserGameData.Add(new UserGameData { UserId = userId, Data = json, UpdatedAt = now });
        else
        {
            row.Data = json;
            row.UpdatedAt = now;
        }
    }
    public static int CurrentJukeboxBgm(int position)
    {
        var activeJukeboxBgm = new List<int>();
        //important first position holds lobby bgm id and second commanders room bgm id
        foreach (var user in Instance.Users)
        {
            if (user.JukeboxBgm == null || user.JukeboxBgm.Count == 0)
            {
                // this if statemet only exists becaus some weird black magic copies default value over and over
                //in the file when its set in public List<int> JukeboxBgm = new List<int>(); 
                //delete when or if it gets fixed

                user.JukeboxBgm = [2, 5];
            }

            activeJukeboxBgm.AddRange(user.JukeboxBgm);
        }

        if (activeJukeboxBgm.Count == 0)
        {
            return 8995001;
        }

        position = (position == 2 && activeJukeboxBgm.Count > 1) ? 2 : 1;
        return activeJukeboxBgm[position - 1];
    }

    public static bool IsSickPulls(User selectedUser)
    {
        if (selectedUser != null)
        {
            return selectedUser.sickpulls;
        }
        else
        {
            throw new Exception($"User not found");
        }
    }
}
