using Microsoft.AspNetCore.Mvc;
using Paseto;
using Paseto.Builder;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models.Admin;
using Phantom.Server.Utils;
using System.Reflection;
using System.Text;

namespace Phantom.Server.Controllers;

public partial class AdminApiController
{
    private static readonly Dictionary<string, Dictionary<int, double>> OverloadOptionsCatalog = new()
    {
        ["EleDmg"] = new()
        {
            { 7000501, 9.54 }, { 7000502, 10.94 }, { 7000503, 12.34 }, { 7000504, 13.75 }, { 7000505, 15.15 },
            { 7000506, 16.55 }, { 7000507, 17.95 }, { 7000508, 19.35 }, { 7000509, 20.75 }, { 7000510, 22.15 },
            { 7000511, 23.56 }, { 7000512, 24.96 }, { 7000513, 26.36 }, { 7000514, 27.76 }, { 7000515, 29.16 }
        },
        ["Hit"] = new()
        {
            { 7000601, 4.77 }, { 7000602, 5.47 }, { 7000603, 6.18 }, { 7000604, 6.88 }, { 7000605, 7.59 },
            { 7000606, 8.29 }, { 7000607, 9.00 }, { 7000608, 9.70 }, { 7000609, 10.40 }, { 7000610, 11.11 },
            { 7000611, 11.81 }, { 7000612, 12.52 }, { 7000613, 13.22 }, { 7000614, 13.93 }, { 7000615, 14.63 }
        },
        ["Ammo"] = new()
        {
            { 7000701, 27.84 }, { 7000702, 31.95 }, { 7000703, 36.06 }, { 7000704, 40.17 }, { 7000705, 44.28 },
            { 7000706, 48.39 }, { 7000707, 52.50 }, { 7000708, 56.60 }, { 7000709, 60.71 }, { 7000710, 64.82 },
            { 7000711, 68.93 }, { 7000712, 73.04 }, { 7000713, 77.15 }, { 7000714, 81.26 }, { 7000715, 85.37 }
        },
        ["Atk"] = new()
        {
            { 7000801, 4.77 }, { 7000802, 5.47 }, { 7000803, 6.18 }, { 7000804, 6.88 }, { 7000805, 7.59 },
            { 7000806, 8.29 }, { 7000807, 9.00 }, { 7000808, 9.70 }, { 7000809, 10.40 }, { 7000810, 11.11 },
            { 7000811, 11.81 }, { 7000812, 12.52 }, { 7000813, 13.22 }, { 7000814, 13.93 }, { 7000815, 14.63 }
        },
        ["ChgDmg"] = new()
        {
            { 7000901, 4.77 }, { 7000902, 5.47 }, { 7000903, 6.18 }, { 7000904, 6.88 }, { 7000905, 7.59 },
            { 7000906, 8.29 }, { 7000907, 9.00 }, { 7000908, 9.70 }, { 7000909, 10.40 }, { 7000910, 11.11 },
            { 7000911, 11.81 }, { 7000912, 12.52 }, { 7000913, 13.22 }, { 7000914, 13.93 }, { 7000915, 14.63 }
        },
        ["ChgSpd"] = new()
        {
            { 7001001, 1.98 }, { 7001002, 2.28 }, { 7001003, 2.57 }, { 7001004, 2.86 }, { 7001005, 3.16 },
            { 7001006, 3.45 }, { 7001007, 3.75 }, { 7001008, 4.04 }, { 7001009, 4.33 }, { 7001010, 4.63 },
            { 7001011, 4.92 }, { 7001012, 5.21 }, { 7001013, 5.51 }, { 7001014, 5.80 }, { 7001015, 6.09 }
        },
        ["Crit"] = new()
        {
            { 7001101, 2.30 }, { 7001102, 2.64 }, { 7001103, 2.98 }, { 7001104, 3.32 }, { 7001105, 3.66 },
            { 7001106, 4.00 }, { 7001107, 4.35 }, { 7001108, 4.69 }, { 7001109, 5.03 }, { 7001110, 5.37 },
            { 7001111, 5.71 }, { 7001112, 6.05 }, { 7001113, 6.39 }, { 7001114, 6.73 }, { 7001115, 7.07 }
        },
        ["CritDmg"] = new()
        {
            { 7001201, 6.64 }, { 7001202, 7.62 }, { 7001203, 8.60 }, { 7001204, 9.58 }, { 7001205, 10.56 },
            { 7001206, 11.54 }, { 7001207, 12.52 }, { 7001208, 13.50 }, { 7001209, 14.48 }, { 7001210, 15.46 },
            { 7001211, 16.44 }, { 7001212, 17.42 }, { 7001213, 18.40 }, { 7001214, 19.38 }, { 7001215, 20.36 }
        },
        ["Def"] = new()
        {
            { 7001301, 4.77 }, { 7001302, 5.47 }, { 7001303, 6.18 }, { 7001304, 6.88 }, { 7001305, 7.59 },
            { 7001306, 8.29 }, { 7001307, 9.00 }, { 7001308, 9.70 }, { 7001309, 10.40 }, { 7001310, 11.11 },
            { 7001311, 11.81 }, { 7001312, 12.52 }, { 7001313, 13.22 }, { 7001314, 13.93 }, { 7001315, 14.63 }
        }
    };

    public static bool CheckAuth(HttpContext context) => GetAuthAdminId(context) != 0;

    /// <summary>The admin account the request's token belongs to, or 0 when it is not a valid admin token.</summary>
    public static ulong GetAuthAdminId(HttpContext context)
    {
        var db = context.RequestServices.GetRequiredService<GameContext>();
        string? authHeader = context.Request.Headers.Authorization.FirstOrDefault();
        string? token = null;
        if (!string.IsNullOrWhiteSpace(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            token = authHeader["Bearer ".Length..].Trim();
        else if (!string.IsNullOrWhiteSpace(context.Request.Cookies["token"]))
            token = context.Request.Cookies["token"];

        if (string.IsNullOrWhiteSpace(token)) return 0;

        try
        {
            PasetoTokenValidationResult encryptionToken = new PasetoBuilder().Use(ProtocolVersion.V4, Purpose.Local)
                .WithKey(JsonDb.Instance.LauncherTokenKey, Encryption.SymmetricKey)
                .Decode(token, new PasetoTokenValidationParameters { ValidateLifetime = true });

            if (encryptionToken.IsValid)
            {
                var id = ((System.Text.Json.JsonElement)encryptionToken.Paseto.Payload["userId"]).GetUInt64();
                if (id == 0) return 0;
                return db.SdkUsers.Any(x => x.ID == id && x.IsAdmin) ? id : 0;
            }
        }
        catch { }

        return 0;
    }

    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        return Ok(new
        {
            serverVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.155.6.11",
            targetVersion = GameConfig.Root.TargetVersion,
            gitCommit = GitUpdateCheck.GitCommit,
            uptimeSeconds = (long)(DateTime.UtcNow - StartedAtUtc).TotalSeconds,
            accounts = dbContext.SdkUsers.Count(),
            jsonUsers = JsonDb.Instance.Users.Count,
            logLevel = JsonDb.Instance.LogLevel.ToString(),
            logLevelValue = (int)JsonDb.Instance.LogLevel,
            activeEventsCount = JsonDb.Instance.ActiveEventBannerIds.Count,
            charactersLoaded = GameData.Instance.CharacterTable.Count
        });
    }

    [HttpGet("config")]
    public IActionResult GetConfig()
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        return Ok(new
        {
            logLevel = (int)JsonDb.Instance.LogLevel,
            logLevels = Enum.GetValues<LogType>().Select(x => new { value = (int)x, name = x.ToString() }),
            targetVersion = GameConfig.Root.TargetVersion,
            enablePurchaseSimulation = GameConfig.Root.EnablePurchaseSimulation,
            archiveUnlockAll = GameConfig.Root.ArchiveUnlockAll
        });
    }

    [HttpPut("config")]
    public IActionResult UpdateConfig([FromBody] GmConfigUpdateRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        if (req.LogLevel.HasValue && Enum.IsDefined(typeof(LogType), req.LogLevel.Value))
        {
            JsonDb.Instance.LogLevel = (LogType)req.LogLevel.Value;
            JsonDb.Save();
        }
        return Ok(new { ok = true, logLevel = (int)JsonDb.Instance.LogLevel, logLevelName = JsonDb.Instance.LogLevel.ToString() });
    }

    [HttpGet("users")]
    public IActionResult GetUsers()
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var gameUsers = dbContext.Users.ToDictionary(u => u.ID);
        var jsonUsers = JsonDb.Instance.Users.ToDictionary(u => u.ID);

        var list = dbContext.SdkUsers.ToList().Select(sdk =>
        {
            gameUsers.TryGetValue(sdk.ID, out var gu);
            jsonUsers.TryGetValue(sdk.ID, out var ju);
            return new
            {
                id = sdk.ID,
                email = sdk.Email ?? "",
                playerName = sdk.PlayerName ?? "",
                nickname = gu?.Nickname ?? sdk.PlayerName ?? "",
                description = gu?.Description ?? "",
                isAdmin = sdk.IsAdmin,
                isBanned = ju?.IsBanned ?? false,
                sickpulls = ju?.sickpulls ?? false,
                ordinaryRecruitEnabled = ju?.OrdinaryRecruitEnabled ?? false,
                unlimitedAdvise = ju?.UnlimitedAdvise ?? false,
                fixedSocialPointsOnBatchReceive = ju?.FixedSocialPointsOnBatchReceive ?? false,
                completeOutpostConstructionOnLoad = ju?.CompleteOutpostConstructionOnLoad ?? false,
                completeLoginStampAttendance = ju?.CompleteLoginStampAttendance ?? false,
                registerTime = sdk.RegisterTime,
                characterCount = ju?.Characters.Count ?? 0,
                lastNormalStageCleared = ju?.LastNormalStageCleared ?? 0
            };
        }).OrderBy(x => x.id).ToList();

        return Ok(list);
    }

    [HttpGet("users/{id}")]
    public IActionResult GetUser(ulong id)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var sdk = dbContext.SdkUsers.Find(id);
        var gu = dbContext.Users.Find(id);
        var ju = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (sdk == null || ju == null) return NotFound(new { error = "user not found" });

        return Ok(new
        {
            id = sdk.ID,
            email = sdk.Email ?? "",
            playerName = sdk.PlayerName ?? "",
            nickname = gu?.Nickname ?? sdk.PlayerName ?? "",
            description = gu?.Description ?? "",
            isAdmin = sdk.IsAdmin,
            isBanned = ju.IsBanned,
            sickpulls = ju.sickpulls,
            ordinaryRecruitEnabled = ju.OrdinaryRecruitEnabled,
            unlimitedAdvise = ju.UnlimitedAdvise,
            fixedSocialPointsOnBatchReceive = ju.FixedSocialPointsOnBatchReceive,
            completeOutpostConstructionOnLoad = ju.CompleteOutpostConstructionOnLoad,
            completeLoginStampAttendance = ju.CompleteLoginStampAttendance,
            characterCount = ju.Characters.Count,
            lastNormalStageCleared = ju.LastNormalStageCleared,
            currencies = ju.Currency.Select(kv => new { type = (int)kv.Key, name = kv.Key.ToString(), amount = kv.Value }).OrderBy(x => x.type)
        });
    }

    [HttpPut("users/{id}")]
    public IActionResult UpdateUser(ulong id, [FromBody] GmUserUpdateRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var sdk = dbContext.SdkUsers.Find(id);
        var gu = dbContext.Users.Find(id);
        var ju = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (sdk == null || gu == null || ju == null) return NotFound(new { error = "user not found" });

        if (req.OrdinaryRecruitEnabled is bool enabled)
        {
            lock (ju)
            {
                if (enabled)
                {
                    try { OrdinaryRecruitRates.BuildPool(ju.OrdinaryRecruit ?? OrdinaryRecruitRates.Defaults); }
                    catch (ArgumentException error) { return BadRequest(new { error = error.Message }); }
                    catch (InvalidOperationException error) { return StatusCode(503, new { error = error.Message }); }
                }
                ju.OrdinaryRecruitEnabled = enabled;
            }
        }

        if (!string.IsNullOrWhiteSpace(req.Email)) sdk.Email = req.Email.Trim();
        if (req.IsAdmin.HasValue) sdk.IsAdmin = req.IsAdmin.Value;
        if (req.Nickname != null) gu.Nickname = req.Nickname;
        if (req.Description != null) gu.Description = req.Description;
        if (req.IsBanned.HasValue) ju.IsBanned = req.IsBanned.Value;
        if (req.Sickpulls.HasValue) ju.sickpulls = req.Sickpulls.Value;
        if (req.UnlimitedAdvise is bool unlimitedAdvise)
            ju.SetUnlimitedAdvise(unlimitedAdvise);
        if (req.FixedSocialPointsOnBatchReceive is bool fixedSocialPointsOnBatchReceive)
        {
            lock (ju)
                ju.FixedSocialPointsOnBatchReceive = fixedSocialPointsOnBatchReceive;
        }
        if (req.CompleteOutpostConstructionOnLoad is bool completeOutpostConstructionOnLoad)
        {
            lock (ju)
                ju.CompleteOutpostConstructionOnLoad = completeOutpostConstructionOnLoad;
        }
        if (req.CompleteLoginStampAttendance is bool completeLoginStampAttendance)
        {
            lock (ju)
                ju.CompleteLoginStampAttendance = completeLoginStampAttendance;
        }

        dbContext.SaveChanges();
        JsonDb.Save();
        return Ok(new { ok = true });
    }

    [HttpPost("users/{id}/password")]
    public IActionResult SetUserPassword(ulong id, [FromBody] GmSetPasswordRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        if (string.IsNullOrEmpty(req.Password)) return BadRequest(new { error = "password is required" });

        var sdk = dbContext.SdkUsers.Find(id);
        if (sdk == null) return NotFound(new { error = "user not found" });

        sdk.PasswordHash = Convert.ToHexString(md5.ComputeHash(Encoding.ASCII.GetBytes(req.Password))).ToLower();
        dbContext.SaveChanges();
        return Ok(new { ok = true });
    }

    [HttpDelete("users/{id}")]
    public IActionResult DeleteUser(ulong id)
    {
        ulong adminId = GetAuthAdminId(HttpContext);
        if (adminId == 0) return Unauthorized(new { error = "unauthorized" });
        // Deleting the account you are logged in with would leave GM Tools without a valid session.
        if (adminId == id) return BadRequest(new { error = "You cannot delete the account you are logged in with." });
        var sdk = dbContext.SdkUsers.Find(id);
        var gu = dbContext.Users.Find(id);
        var ju = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (sdk == null || gu == null || ju == null) return NotFound(new { error = "user not found" });

        dbContext.Triggers.RemoveRange(dbContext.Triggers.Where(t => t.UserId == id));
        dbContext.CharacterToggles.RemoveRange(dbContext.CharacterToggles.Where(t => t.UserId == id));
        dbContext.Users.Remove(gu);
        dbContext.SdkUsers.Remove(sdk);
        dbContext.SaveChanges();

        JsonDb.Instance.Users.Remove(ju);
        JsonDb.Save();
        return Ok(new { ok = true });
    }

    [HttpGet("users/{id}/currencies")]
    public IActionResult GetCurrencies(ulong id)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });

        return Ok(new
        {
            userId = id,
            availableTypes = Enum.GetValues<CurrencyType>().Select(c => new { value = (int)c, name = c.ToString() }),
            currencies = user.Currency.Select(kv => new { type = (int)kv.Key, name = kv.Key.ToString(), amount = kv.Value }).OrderBy(x => x.type)
        });
    }

    [HttpPost("users/{id}/currencies")]
    public IActionResult AddCurrency(ulong id, [FromBody] GmCurrencyRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });
        if (!Enum.IsDefined(typeof(CurrencyType), req.Type)) return BadRequest(new { error = "invalid currency type" });

        user.AddCurrency((CurrencyType)req.Type, req.Amount);
        JsonDb.Save();
        return Ok(new
        {
            ok = true,
            currencies = user.Currency.Select(kv => new { type = (int)kv.Key, name = kv.Key.ToString(), amount = kv.Value }).OrderBy(x => x.type)
        });
    }

    [HttpGet("users/{id}/characters")]
    public IActionResult GetUserCharacters(ulong id, [FromQuery] string? lang)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        if (!string.IsNullOrWhiteSpace(lang)) SetRequestLanguage(lang);

        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });

        var gearDict = user.EquipmentAwakenings.GroupBy(a => a.Isn).ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.IsNewData).First());
        var itemsByCsn = user.Items.GroupBy(i => i.Csn).ToDictionary(g => g.Key, g => g.ToList());

        var chars = user.Characters.Select(c =>
        {
            GameData.Instance.CharacterTable.TryGetValue(c.Tid, out var record);
            int gearCount = itemsByCsn.TryGetValue(c.Csn, out var items) ? items.Count(i => gearDict.ContainsKey(i.Isn)) : 0;
            string elementName = "";
            if (record?.ElementId is { Length: > 0 } && GameData.Instance.ElementTable.TryGetValue(record.ElementId[0], out var el))
                elementName = LookupRealName(el.ElementNameLocalekey ?? "");
            string weaponType = "";
            if (record != null && GameData.Instance.CharacterShotTable.TryGetValue(record.ShotId, out var shot) && shot.WeaponType != WeaponType.None)
                weaponType = shot.WeaponType.ToString();

            return new
            {
                csn = c.Csn,
                tid = c.Tid,
                resourceId = record?.ResourceId ?? 0,
                costumeIndex = c.CostumeId != 0 && GameData.Instance.CharacterCostumeTable.TryGetValue(c.CostumeId, out var costume) ? costume.CostumeIndex : 0,
                name = ResolveCharacterName(record, c.Tid),
                manufacturer = record?.CorporationSubType == CorporationSubType.OVERSPEC
                    ? record.CorporationSubType.ToString()
                    : record?.Corporation.ToString() ?? "Unknown",
                level = user.GetCharacterLevel(c.Csn, c.Level),
                isSynchro = user.GetSynchro(c.Csn),
                skill1 = c.Skill1Lvl,
                skill2 = c.Skill2Lvl,
                burstSkill = c.UltimateLevel,
                grade = c.Grade,
                rarity = record?.OriginalRare.ToString() ?? "Unknown",
                elementName,
                weaponType,
                gearCount
            };
        }).OrderBy(c => c.manufacturer).ThenBy(c => c.name, StringComparer.OrdinalIgnoreCase).ToList();

        return Ok(new { characters = chars, overloadOptions = OverloadOptionsCatalog });
    }

    [HttpGet("users/{id}/characters/{csn}")]
    public IActionResult GetCharacterDetail(ulong id, long csn, [FromQuery] string? lang)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        if (!string.IsNullOrWhiteSpace(lang)) SetRequestLanguage(lang);

        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });

        var character = user.Characters.FirstOrDefault(c => c.Csn == csn);
        if (character == null) return NotFound(new { error = "character not found" });

        var gearDict = user.EquipmentAwakenings.GroupBy(a => a.Isn).ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.IsNewData).First());
        var gearItems = user.Items.Where(i => i.Csn == csn && gearDict.ContainsKey(i.Isn)).ToList();
        GameData.Instance.CharacterTable.TryGetValue(character.Tid, out var record);

        var gears = gearItems.Select(gear => new
        {
            gearIsn = gear.Isn,
            gearName = GameData.Instance.ItemEquipTable.TryGetValue(gear.ItemType, out var eq) ? LookupRealName(eq.NameLocalkey ?? "") : $"Gear {gear.ItemType}",
            gearType = GameData.Instance.GetItemSubType(gear.ItemType) switch
            {
                ItemSubType.ModuleA => "Head",
                ItemSubType.ModuleB => "Body",
                ItemSubType.ModuleC => "Arm",
                ItemSubType.ModuleD => "Leg",
                _ => "Unknown"
            },
            gearLevel = gear.Level,
            option1Id = gearDict[gear.Isn].Option.Option1Id,
            option2Id = gearDict[gear.Isn].Option.Option2Id,
            option3Id = gearDict[gear.Isn].Option.Option3Id
        }).ToList();

        return Ok(new
        {
            csn = character.Csn,
            tid = character.Tid,
            name = ResolveCharacterName(record, character.Tid),
            level = user.GetCharacterLevel(character.Csn, character.Level),
            skill1 = character.Skill1Lvl,
            skill2 = character.Skill2Lvl,
            burstSkill = character.UltimateLevel,
            grade = character.Grade,
            gears,
            overloadOptions = OverloadOptionsCatalog
        });
    }

    [HttpPut("users/{id}/characters/{csn}")]
    public IActionResult UpdateCharacter(ulong id, long csn, [FromBody] GmCharacterUpdateRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });

        var character = user.Characters.FirstOrDefault(c => c.Csn == csn);
        if (character == null) return NotFound(new { error = "character not found" });

        if (req.Skill1.HasValue) character.Skill1Lvl = Math.Clamp(req.Skill1.Value, 1, 10);
        if (req.Skill2.HasValue) character.Skill2Lvl = Math.Clamp(req.Skill2.Value, 1, 10);
        if (req.BurstSkill.HasValue) character.UltimateLevel = Math.Clamp(req.BurstSkill.Value, 1, 10);

        if (req.Gears != null)
        {
            foreach (var g in req.Gears)
            {
                var item = user.Items.FirstOrDefault(i => i.Isn == g.GearIsn && i.Csn == csn);
                var awakening = user.EquipmentAwakenings.Where(a => a.Isn == g.GearIsn).OrderByDescending(a => a.IsNewData).FirstOrDefault();
                if (item == null || awakening == null) continue;
                item.Level = Math.Clamp(g.GearLevel, 0, 5);
                awakening.Option.Option1Id = g.Option1Id;
                awakening.Option.Option2Id = g.Option2Id;
                awakening.Option.Option3Id = g.Option3Id;
            }
        }

        JsonDb.Save();
        return Ok(new { ok = true });
    }

    [HttpGet("events")]
    public IActionResult GetEvents()
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var active = JsonDb.Instance.ActiveEventBannerIds.ToHashSet();
        var banners = GameData.Instance.LobbyPrivateBannerTable.Values
            .OrderByDescending(b => b.Id)
            .Select(b => new
            {
                id = b.Id,
                name = BannerName(b),
                eventId = b.EventId,
                active = active.Contains(b.Id)
            }).ToList();

        return Ok(new { activeIds = JsonDb.Instance.ActiveEventBannerIds, banners });
    }

    private static string BannerName(LobbyPrivateBannerRecord b)
    {
        if (GameData.Instance.eventManagers.TryGetValue(b.EventId, out var em) && !string.IsNullOrWhiteSpace(em.NameLocalkey))
        {
            var name = LookupRealName(em.NameLocalkey);
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        return !string.IsNullOrWhiteSpace(b.PrivateBannerResource) ? b.PrivateBannerResource : $"Banner #{b.Id}";
    }

    [HttpGet("coop")]
    public IActionResult GetCoop()
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var current = LobbyServer.Event.EventHelper.GetCurrentCoopEvent(GameData.Instance.eventManagers.Values);
        var events = LobbyServer.Event.EventHelper.CoopEvents(GameData.Instance.eventManagers.Values)
            .OrderByDescending(em => em.Id)
            .Select(em =>
            {
                var raid = LobbyServer.PartyMatch.MultiRaidHelper.RaidForEvent(em.Id);
                string boss = raid?.Name is { Length: > 0 } n && n.Contains(':') ? LookupRealName(n) : "";
                if (boss.Contains(':')) boss = "";
                string name = !string.IsNullOrWhiteSpace(em.NameLocalkey) ? LookupRealName(em.NameLocalkey) : "";
                if (name.Contains(':')) name = "";
                return new { id = em.Id, name, boss };
            }).ToList();
        return Ok(new { currentId = current?.Id ?? 0, day = JsonDb.Instance.CoopEventDay, events });
    }

    [HttpPost("coop")]
    public IActionResult SetCoop([FromBody] GmCoopRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        if (req.EventId != 0 && !LobbyServer.Event.EventHelper.CoopEvents(GameData.Instance.eventManagers.Values).Any(em => em.Id == req.EventId))
            return BadRequest(new { error = "not a co-op event" });
        if (req.Day is < 1 or > 30) return BadRequest(new { error = "day must be 1-30" });
        JsonDb.Instance.CoopEventId = req.EventId;
        JsonDb.Instance.CoopEventDay = req.Day;
        JsonDb.Save();
        return Ok(new { ok = true });
    }

    public class GmCoopRequest
    {
        public int EventId { get; set; }
        public int Day { get; set; } = 1;
    }

    [HttpGet("soloRaid")]
    public IActionResult GetSoloRaid()
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var seasons = LobbyServer.Soloraid.SoloRaidHelper.GetSeasons().Select(season =>
        {
            string boss = !string.IsNullOrWhiteSpace(season.Preset.WaveName) ? LookupRealName(season.Preset.WaveName) : "";
            return new { id = season.Raid.Id, boss = boss.Contains(':') ? "" : boss };
        }).ToList();
        return Ok(new
        {
            currentId = LobbyServer.Soloraid.SoloRaidHelper.GetRaidId(),
            enabled = LobbyServer.Soloraid.SoloRaidHelper.IsOpen,
            seasons
        });
    }

    [HttpPost("soloRaid")]
    public IActionResult SetSoloRaid([FromBody] GmSoloRaidRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        if (req.SoloRaidId != 0 && !LobbyServer.Soloraid.SoloRaidHelper.GetSeasons().Any(season => season.Raid.Id == req.SoloRaidId))
            return BadRequest(new { error = "not a Solo Raid season" });
        JsonDb.Instance.SoloRaidId = req.SoloRaidId;
        JsonDb.Instance.SoloRaidClosed = !req.Enabled;
        JsonDb.Save();
        return Ok(new { ok = true });
    }

    public class GmSoloRaidRequest
    {
        public int SoloRaidId { get; set; }
        public bool Enabled { get; set; } = true;
    }

    [HttpPut("events")]
    public IActionResult UpdateEvents([FromBody] GmEventsUpdateRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        List<int> selected = req.ActiveBannerIds ?? [];
        if (!selected.ToHashSet().SetEquals(JsonDb.Instance.ActiveEventBannerIds)) LobbyServer.Event.EventPeriods.Restart();
        JsonDb.Instance.ActiveEventBannerIds = selected;
        JsonDb.Save();
        return Ok(new { ok = true, activeIds = JsonDb.Instance.ActiveEventBannerIds });
    }

    [HttpPost("events/activate-latest")]
    public IActionResult ActivateLatestEvent()
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var latest = GameData.Instance.LobbyPrivateBannerTable.Values.LastOrDefault();
        if (latest != null)
        {
            if (!JsonDb.Instance.ActiveEventBannerIds.SequenceEqual([latest.Id])) LobbyServer.Event.EventPeriods.Restart();
            JsonDb.Instance.ActiveEventBannerIds = [latest.Id];
            JsonDb.Save();
        }
        return Ok(new { ok = true, activeIds = JsonDb.Instance.ActiveEventBannerIds });
    }

    [HttpGet("users/{id}/messenger")]
    public IActionResult GetMessenger(ulong id)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });
        return Ok(messengerAdmin.BuildModel(user));
    }

    [HttpPost("users/{id}/messenger/create")]
    public IActionResult CreateMessenger(ulong id, [FromBody] CreateMessengerMessageModel model)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });
        if (!messengerAdmin.TryCreate(user, model, out string error)) return BadRequest(new { error });
        JsonDb.Save();
        return Ok(new { ok = true });
    }

    [HttpPost("users/{id}/messenger/update")]
    public IActionResult UpdateMessenger(ulong id, [FromBody] UpdateMessengerMessageModel model)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });
        if (!messengerAdmin.TryUpdateState(user, model, out string error)) return BadRequest(new { error });
        JsonDb.Save();
        return Ok(new { ok = true });
    }

    [HttpPost("users/{id}/messenger/delete")]
    public IActionResult DeleteMessenger(ulong id, [FromBody] GmMessengerSeqRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });
        if (!messengerAdmin.TryDelete(user, req.Seq, out string error)) return BadRequest(new { error });
        JsonDb.Save();
        return Ok(new { ok = true });
    }

    [HttpPost("users/{id}/messenger/restore")]
    public IActionResult RestoreMessenger(ulong id, [FromBody] GmMessengerRestoreRequest req)
    {
        if (!CheckAuth(HttpContext)) return Unauthorized(new { error = "unauthorized" });
        var user = JsonDb.Instance.Users.FirstOrDefault(x => x.ID == id);
        if (user == null) return NotFound(new { error = "user not found" });
        if (!messengerAdmin.TryRestore(user, req.AuditId, out string error)) return BadRequest(new { error });
        JsonDb.Save();
        return Ok(new { ok = true });
    }
}

public class GmConfigUpdateRequest
{
    public int? LogLevel { get; set; }
}

public class GmUserUpdateRequest
{
    public string? Email { get; set; }
    public string? Nickname { get; set; }
    public string? Description { get; set; }
    public bool? IsAdmin { get; set; }
    public bool? IsBanned { get; set; }
    public bool? Sickpulls { get; set; }
    public bool? OrdinaryRecruitEnabled { get; set; }
    public bool? UnlimitedAdvise { get; set; }
    public bool? FixedSocialPointsOnBatchReceive { get; set; }
    public bool? CompleteOutpostConstructionOnLoad { get; set; }
    public bool? CompleteLoginStampAttendance { get; set; }
}

public class GmSetPasswordRequest
{
    public string Password { get; set; } = "";
}

public class GmCurrencyRequest
{
    public int Type { get; set; }
    public long Amount { get; set; }
}

public class GmCharacterUpdateRequest
{
    public int? Skill1 { get; set; }
    public int? Skill2 { get; set; }
    public int? BurstSkill { get; set; }
    public List<GmGearUpdateDto>? Gears { get; set; }
}

public class GmGearUpdateDto
{
    public long GearIsn { get; set; }
    public int GearLevel { get; set; }
    public int Option1Id { get; set; }
    public int Option2Id { get; set; }
    public int Option3Id { get; set; }
}

public class GmEventsUpdateRequest
{
    public List<int>? ActiveBannerIds { get; set; }
}

public class GmMessengerSeqRequest
{
    public long Seq { get; set; }
}

public class GmMessengerRestoreRequest
{
    public string AuditId { get; set; } = "";
}
