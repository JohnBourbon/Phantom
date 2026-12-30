using ASodium;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using Google.Protobuf;
using Paseto;
using Paseto.Builder;
using System.Text.Json;

namespace Phantom.Server.LobbyServer;

public static class LobbyHandler
{
    private static readonly Dictionary<string, Type> Handlers = [];
    static LobbyHandler()
    {
        foreach (System.Type type in typeof(LobbyMessage).Assembly.GetTypes())
        {
            if (type.GetCustomAttributes(typeof(GameRequestAttribute), true).Length > 0)
            {
                GameRequestAttribute? attrib = (GameRequestAttribute?)Attribute.GetCustomAttribute(type, typeof(GameRequestAttribute));
                if (attrib == null)
                {
                    Logging.WriteLine("WARNING: Failed to get attribute for " + type.FullName, LogType.Warning);
                    continue;
                }


                if (!type.IsAbstract && typeof(LobbyMessage).IsAssignableFrom(type))
                {
                    Handlers.Add(attrib.Url, type);
                    foreach (string alias in attrib.Aliases)
                        Handlers.Add(alias, type);
                }
                else
                {
                    Logging.WriteLine($"WARNING: Type {type.FullName} has PacketPathAttribute but does not implement LobbyMsgHandler", LogType.Warning);
                }
            }
        }
    }
    public static async Task DispatchSingle(HttpContext ctx)
    {

        string fullPath = ctx.Request.Path.Value ?? throw new Exception();
        string path = fullPath.Replace("/v1", "");


        // handle authentication
        if (ctx.Request.Headers.ContainsKey("Authorization"))
        {
            try
            {
                PasetoTokenValidationResult encryptionToken = new PasetoBuilder().Use(ProtocolVersion.V4, Purpose.Local)
                           .WithKey(JsonDb.Instance.LauncherTokenKey, Encryption.SymmetricKey)
                           .Decode(ctx.Request.Headers.Authorization.ToString().Replace("Bearer ", ""), new PasetoTokenValidationParameters() { ValidateLifetime = true });

                if (encryptionToken.IsValid)
                {
                    var id = ((System.Text.Json.JsonElement)encryptionToken.Paseto.Payload["userId"]).GetUInt64();

                    if (id == 0) throw new Exception("403");

                    ctx.Items["UserID"] = id;
                }
            }
            catch
            {

            }
        }

        if (!Handlers.TryGetValue(path, out var handlerType))
        {
            Logging.WriteLine($"[LobbyHandler] No handler for: {path}", LogType.Error);
            log4net.LogManager.GetLogger(typeof(LobbyHandler)).Warn($"No handler for: {path}");
            //ctx.Response.StatusCode = 404;

            // to prevent "reloading" of the game for now, return empty response
            // this may cause more problems later on

            await new EmptyHandler().HandleAsync(ctx);
        }
        else
        {
            try
            {
                // LobbyMessage stores the request context and authenticated user on the instance.
                var handler = (LobbyMessage)Activator.CreateInstance(handlerType)!;
                await handler.HandleAsync(ctx);
            }
            catch (Exception ex)
            {
                // A handler can throw when its request body failed to decrypt (empty body)
                // or hits missing data. Fall back to an empty response instead of a 500 so
                // the client keeps going (e.g. past the user-info sync) instead of logging out.
                Logging.WriteLine($"[LobbyHandler] handler for {path} threw, returning empty: {ex.Message}", LogType.Error);
                if (!ctx.Response.HasStarted)
                    await new EmptyHandler().HandleAsync(ctx);
            }
            return;
        }
    }

    /// <summary>
    /// Private key, Token
    /// </summary>
    /// <param name="publicKey"></param>
    /// <returns></returns>
    public static GameClientInfo GenGameClientTok(ByteString publicKey, ulong userId)
    {
        string token = Rng.RandomString(381);

        GameClientInfo info = new() { ClientPublicKey = [.. publicKey] };

        SodiumKeyExchangeSharedSecretBox box = SodiumKeyExchange.CalculateServerSharedSecret(JsonDb.ServerPublicKey, JsonDb.ServerPrivateKey, [.. publicKey]);

        info.Keys = box;
        info.ClientAuthToken = token;

        if (userId == 0)
            throw new Exception("expected user account");

        info.UserId = userId;

        return info;
    }

    public static GameClientInfo? GetInfo(string token)
    {
        PasetoTokenValidationResult encryptionToken = new PasetoBuilder().Use(ProtocolVersion.V4, Purpose.Local)
                         .WithKey(JsonDb.Instance.LauncherTokenKey, Encryption.SymmetricKey)
                         .Decode(token, new PasetoTokenValidationParameters() { ValidateLifetime = true }) ?? throw new Exception("failed to decrypt");
        JsonElement elem = (encryptionToken.Paseto.Payload["data"] as System.Text.Json.JsonElement?) ?? throw new Exception("expected data field in auth token");

        string p = elem.GetString() ?? throw new Exception("auth token cannot be null");

        return JsonSerializer.Deserialize<GameClientInfo>(p ?? throw new Exception("data cannot be null"));
    }

    public static void Init()
    {
        // By calling this function, we force .NET to initialize handler dictanary to catch errors early on.
    }

    public static NetUserData CreateNetUserDataFromUser(User user)
    {
        NetUserData ret = new()
        {
            Lv = user.userPointData.UserLevel,
            Exp = user.userPointData.ExperiencePoint,
            CostumeLv = 1,
            Frame = user.ProfileFrame,
            Icon = user.ProfileIconId,
            IconPrism = user.ProfileIconIsPrism,
            InfraCoreExp = user.InfraCoreExp,
            InfraCoreLv = user.InfraCoreLvl,
            ArenaCount = Arena.UnavailableArena.RookiePlayCount,
            SpecialArenaCount = Arena.UnavailableArena.SpecialPlayCount,
            Desc = user.Description
        };


        // Restore completed tutorials.
        foreach (KeyValuePair<int, ClearedTutorialData> item in user.ClearedTutorialDataNew)
        {
            ret.Tutorials.Add(new NetTutorialData()
            {
                GroupId = item.Key,
                LastClearedTid = item.Value.Id,
                LastClearedVersion = item.Value.VersionGroup
            });
        }

        ret.CounselCount = user.GetDailyCounselCount();
        ret.OutpostFastBattleCount = user.ResetableData.WipeoutCount;        
        return ret;
    }
    public static NetWholeUserData CreateWholeUserDataFromDbUser(User user)
    {
        using var ctx1 = GameContext.CreateNew();
        var userDB = ctx1.Users.Find((ulong)user.ID);
        NetWholeUserData ret = new()
        {
            Lv = user.userPointData.UserLevel,
            Frame = user.ProfileFrame,
            Icon = user.ProfileIconId,
            IconPrism = user.ProfileIconIsPrism,
            UserTitleId = user.TitleId,
            Nickname = userDB.Nickname,
            Usn = (long)user.ID,
            TeamCombat = NetUtils.GetDisplayedTeamCombat(user),
            LastActionAt = user.LastLogin.Ticks,
            Server = 1001
        };

        return ret;
    }

    public static NetWholeUserData CreateWholeUserDataFromDbUser(ulong id)
    {
        using var ctx2 = GameContext.CreateNew();
        var userDB = ctx2.Users.Find((ulong)id);
        var user = JsonDb.Instance.Users.Where(x=>x.ID == id).FirstOrDefault();
        NetWholeUserData ret = new()
        {
            Lv = user.userPointData.UserLevel,
            Frame = user.ProfileFrame,
            Icon = user.ProfileIconId,
            IconPrism = user.ProfileIconIsPrism,
            UserTitleId = user.TitleId,
            Nickname = userDB.Nickname,
            Usn = (long)user.ID,
            TeamCombat = NetUtils.GetDisplayedTeamCombat(user),
            LastActionAt = user.LastLogin.Ticks,
            Server = 1001
        };

        return ret;
    }
}

public class GameClientInfo
{
    /// <summary>
    /// Client public key generated by game client
    /// </summary>
    public byte[] ClientPublicKey { get; set; } = [];
    /// <summary>
    /// Authentication token
    /// </summary>
    public string ClientAuthToken { get; set; } = "";
    /// <summary>
    /// Rx/Tx key pair
    /// </summary>
    public SodiumKeyExchangeSharedSecretBox Keys { get; set; } = new();
    /// <summary>
    /// User ID of the user
    /// </summary>
    public ulong UserId { get; set; }
}
