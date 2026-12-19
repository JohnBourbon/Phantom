using Phantom.Server.Data;
using Phantom.Server.Database;
using Google.Protobuf.Collections;
using Microsoft.AspNetCore.Mvc;
using Paseto;
using Paseto.Builder;

namespace Phantom.Server.Utils;

public class NetUtils
{
    public const string InvalidSessionErrorType = "urn:shiftup:nikke:client-alert";
    public const string AnticheatError = "urn:shiftup:nikke:kicked-session";
    public static (SdkUser?, AccessToken?) GetUser(string tokToCheck, HttpContext context)
    {
        if (string.IsNullOrEmpty(tokToCheck))
            throw new Exception("missing auth token");


        var db = context.RequestServices.GetRequiredService<GameContext>();

        PasetoTokenValidationResult encryptionToken = new PasetoBuilder().Use(ProtocolVersion.V4, Purpose.Local)
                .WithKey(JsonDb.Instance.LauncherTokenKey, Encryption.SymmetricKey)
                .Decode(tokToCheck, new PasetoTokenValidationParameters() { ValidateLifetime = true });

        if (encryptionToken.IsValid)
        {
            var id = ((System.Text.Json.JsonElement)encryptionToken.Paseto.Payload["userId"]).GetUInt64();


            // TODO: Paseto tokens do not support updatin expiration time, probably should use asp.net auth methods
            return (db.SdkUsers.Find(id), new()
            {
                Token = tokToCheck,
                ExpirationTime = new DateTimeOffset(DateTime.Now.AddDays(2)).ToUnixTimeSeconds() //new DateTimeOffset(((System.Text.Json.JsonElement)encryptionToken.Paseto.Payload["exp"]).GetDateTime()).ToUnixTimeSeconds()
            });
        }

        return (null, null);
    }
    public static NetUserItemData ToNet(DbItemData item)
    {
        return new()
        {
            Corporation = item.Corp,
            Count = item.Count,
            Csn = item.Csn,
            Exp = item.Exp,
            Isn = item.Isn,
            Lv = item.Level,
            Position = item.Position,
            Tid = item.ItemType
        };
    }

    internal static NetUserItemData UserItemDataToNet(DbItemData item)
    {
        return new NetUserItemData()
        {
            Count = item.Count,
            Tid = item.ItemType,
            Csn = item.Csn,
            Lv = item.Level,
            Exp = item.Exp,
            Corporation = item.Corp,
            Isn = item.Isn,
            Position = item.Position
        };
    }

    internal static NetItemData ItemDataToNet(DbItemData item, int? count = null)
    {
        return new NetItemData()
        {
            Count = count ?? item.Count,
            Tid = item.ItemType,
            Corporation = item.Corp,
            Isn = item.Isn,
        };
    }


    public static List<NetUserItemData> GetUserItems(User user)
    {
        List<NetUserItemData> ret = [];
        Dictionary<int, NetUserItemData> itemDictionary = [];

        foreach (DbItemData? item in user.Items.ToList())
        {
            if (item.Csn == 0)
            {
                if (itemDictionary.TryGetValue(item.ItemType, out NetUserItemData? value))
                {
                    value.Count++;
                }
                else
                {
                    itemDictionary[item.ItemType] = UserItemDataToNet(item);
                }
            }
            else
            {
                itemDictionary[item.ItemType] = UserItemDataToNet(item);
            }
        }

        return ret;
    }

    public static int GetItemPos(User user, long isn)
    {
        foreach (DbItemData item in user.Items)
        {
            if (item.Isn == isn)
            {
                var subType = GameData.Instance.GetItemSubType(item.ItemType);
                switch (subType)
                {
                    case ItemSubType.ModuleA:
                        return 0;
                    case ItemSubType.ModuleB:
                        return 1;
                    case ItemSubType.ModuleC:
                        return 2;
                    case ItemSubType.ModuleD:
                        return 3;
                    case ItemSubType.HarmonyCube:
                        return GetHarmonyCubePosition(item.ItemType);
                    default:
                        Console.WriteLine("Unknown item subtype: " + subType);
                        break;
                }
                break;
            }
        }

        return 0;
    }

    public static int GetHarmonyCubePosition(int itemType)
    {
        if (GameData.Instance.ItemHarmonyCubeTable.TryGetValue(itemType, out ItemHarmonyCubeRecord? harmonyCube))
        {
            return harmonyCube.LocationId;
        }
        return 1;
    }
    /// <summary>
    /// Takes multiple NetRewardData objects and merges it into one. Note that this function expects that rewards are already applied to user object.
    /// </summary>
    /// <param name="rewards">list of rewards</param>
    /// <param name="user">user to pull old currency count from</param>
    /// <returns></returns>
    public static NetRewardData MergeRewards(List<NetRewardData> rewards, User user)
    {
        NetRewardData result = new();

        Dictionary<int, long> currencyDict = [];
        List<NetItemData> items = [];

        foreach (NetRewardData reward in rewards)
        {
            foreach (NetCurrencyData? c in reward.Currency)
            {
                if (currencyDict.ContainsKey(c.Type))
                    currencyDict[c.Type] += c.Value;
                else
                    currencyDict.Add(c.Type, c.Value);
            }

            foreach (NetItemData? item in reward.Item)
            {
                items.Add(item);
            }

            foreach (NetUserItemData? item in reward.UserItems)
            {
                // TODO: do these need to be combined?
                result.UserItems.Add(item);
            }

            foreach (NetPointData? item in reward.Point)
            {
                result.Point.Add(item);
            }

            foreach (int item in reward.JukeboxBgm)
            {
                result.JukeboxBgm.Add(item);
            }

            foreach (NetCharacterData? c in reward.Character)
            {
                Logging.WriteLine("MergeRewards - TODO Character", LogType.Error);
            }

            if (reward.InfraCoreExp != null)
                result.InfraCoreExp = reward.InfraCoreExp;
        }

        foreach (KeyValuePair<int, long> c in currencyDict)
        {
            result.Currency.Add(new NetCurrencyData() { Value = c.Value, Type = c.Key, FinalValue = user.Currency[(CurrencyType)c.Key] });
        }

        // TODO is this right?
        foreach (NetItemData c in items)
        {
            result.Item.Add(c);
        }
        return result;
    }

    private static long CalcOutpostRewardAmount(int value, double ratio, double boost, double elapsedMinutes)
    {
        double baseValue = value * ratio / 10000.0;
        double minuteValue = baseValue + baseValue * boost / 100.0;


        return (long)Math.Floor(minuteValue * elapsedMinutes);
    }

    public static double CalculateBoostValueForOutpost(User user, CurrencyType type)
    {
        return user.GetOutpostAcademyBuffs().GetTotalPercentages(type) / 100.0;
    }

    public static long GetOutpostRewardAmount(User user, CurrencyType type, double mins, bool includeBoost)
    {
        OutpostBattleRecord battleData = GameData.Instance.OutpostBattle[user.OutpostBattleLevel.Level];

        int value = 0;
        double ratio = 0;
        double boost = 1.0;
        if (includeBoost)
            boost += CalculateBoostValueForOutpost(user, type);

        switch (type)
        {
            case CurrencyType.CharacterExp2:
                value = battleData.CharacterExp2;
                ratio = 1;
                break;
            case CurrencyType.CharacterExp:
                value = battleData.CharacterExp1;
                ratio = 3;
                break;
            case CurrencyType.Gold:
                value = battleData.Credit;
                ratio = 3;
                break;
            case CurrencyType.UserExp:
                value = battleData.UserExp;
                ratio = 1;
                break;
        }
        return CalcOutpostRewardAmount(value, ratio, boost, mins);
    }

    private static long GetOutpostRewardAmount(User user, CurrencyType type, double mins, bool includeBoost, double ratio)
    {
        OutpostBattleRecord battleData = GameData.Instance.OutpostBattle[user.OutpostBattleLevel.Level];
        double boost = 1.0;
        if (includeBoost)
            boost += CalculateBoostValueForOutpost(user, type);

        int value = type switch
        {
            CurrencyType.CharacterExp2 => battleData.CharacterExp2,
            CurrencyType.CharacterExp => battleData.CharacterExp1,
            CurrencyType.Gold => battleData.Credit,
            CurrencyType.UserExp => battleData.UserExp,
            _ => 0
        };

        return CalcOutpostRewardAmount(value, ratio, boost, mins);
    }

    private static void AddOutpostRewardCurrency(User user, NetRewardData reward, CurrencyType type, TimeSpan duration, bool addToUser, double ratio)
    {
        long rewardValue = GetOutpostRewardAmount(user, type, duration.TotalMinutes, true, ratio);
        long finalValue;

        if (addToUser)
        {
            user.AddCurrency(type, rewardValue);
            finalValue = user.GetCurrencyVal(type);
        }
        else
        {
            finalValue = user.Currency.TryGetValue(type, out long currentValue) ? currentValue + rewardValue : rewardValue;
        }

        reward.Currency.Add(new NetCurrencyData()
        {
            Type = (int)type,
            Value = rewardValue,
            FinalValue = finalValue
        });
    }

    private static readonly long OutpostNormalLimit = TimeSpan.FromHours(24).Ticks;
    private static readonly long OutpostOverflowLimit = TimeSpan.FromDays(14).Ticks;

    internal static NetOutpostBattleTime GetOutpostBattleTime(TimeSpan elapsed)
    {
        long ticks = Math.Max(0, elapsed.Ticks);
        return new()
        {
            MaxBattleTime = OutpostNormalLimit,
            MaxOverBattleTime = OutpostOverflowLimit,
            BattleTime = Math.Min(ticks, OutpostNormalLimit),
            OverBattleTime = Math.Clamp(ticks - OutpostNormalLimit, 0, OutpostOverflowLimit)
        };
    }

    internal static NetRewardData GetAccumulatedOutpostReward(User user, NetOutpostBattleTime time,
        bool addToUser = false)
    {
        const decimal overflowRate = 0.15m;
        var effectiveTime = TimeSpan.FromTicks(time.BattleTime + (long)(time.OverBattleTime * overflowRate));
        return GetOutpostReward(user, effectiveTime, addToUser);
    }

    public static NetRewardData GetOutpostReward(User user, TimeSpan duration, bool addToUser = false)
    {
        NetRewardData result = new();

        AddOutpostRewardCurrency(user, result, CurrencyType.CharacterExp2, duration, addToUser, 1);
        AddOutpostRewardCurrency(user, result, CurrencyType.CharacterExp, duration, addToUser, 3);
        AddOutpostRewardCurrency(user, result, CurrencyType.Gold, duration, addToUser, 3);
        AddOutpostRewardCurrency(user, result, CurrencyType.UserExp, duration, addToUser, 3);

        AddOutpostItemRewards(user, ref result, duration, addToUser);
        return result;
    }

    private static void AddOutpostItemRewards(User user, ref NetRewardData result, TimeSpan duration,
        bool addToUser)
    {
        var data = GameData.Instance;
        var defense = data.OutpostBattle[user.OutpostBattleLevel.Level];
        foreach (var drop in defense.OutpostRewardList ?? [])
        {
            if (drop.ItemType != PrepareRewardType.ItemRandom || drop.TimeSec <= 0 || drop.ItemValue <= 0)
                continue;

            int rolls = (int)(duration.Ticks / TimeSpan.FromSeconds(drop.TimeSec).Ticks) * drop.ItemValue;
            if (rolls == 0)
                continue;

            var outcomes = data.RandomItem.Values
                .Where(row => row.GroupId == drop.ItemId && row.Ratio > 0).ToArray();
            if (outcomes.Length == 0)
                continue;

            if (!addToUser)
            {
                if (drop.ViewItemId > 0)
                    result.Item.Add(new NetItemData { Tid = drop.ViewItemId, Count = rolls });
                continue;
            }

            for (int i = 0; i < rolls; i++)
            {
                var outcome = Rng.PickWeightedItem(outcomes);
                int count = (int)Random.Shared.NextInt64(outcome.RewardValueMin, (long)outcome.RewardValueMax + 1);
                var type = outcome.RewardType;
                if (type == RewardType.Item && data.ItemEquipTable.ContainsKey(outcome.RewardId))
                    type = RewardType.EquipmentNone;

                RewardUtils.AddSingleObject(user, ref result, outcome.RewardId, type, count);
            }
        }
    }

    internal static List<NetTimeReward> GetOutpostTimeReward(User user)
    {
        List<NetTimeReward> res = [];

        // NetTimeRewardBuff
        // FunctionType: 1: value increase, 2: percentage increase
        // Tid: Outpost building ID

        var academyBuffs = user.GetOutpostAcademyBuffs();

        NetTimeReward goldBuff = new()
        {
            UseId = 1,
            ValuePerMinAfterBuff = GetOutpostRewardAmount(user, CurrencyType.Gold, 1, true) * 10000,
            ValuePerMinBeforeBuff = GetOutpostRewardAmount(user, CurrencyType.Gold, 1, false) * 10000
        };
        foreach (int item in academyBuffs.CreditPercentages)
        {
            goldBuff.Buffs.Add(new NetTimeRewardBuff() { Tid = 22401, FunctionType = 2, SourceType = OutpostBuffSourceType.TacticAcademy, Value = item });
        }


        NetTimeReward battleDataBuff = new()
        {
            UseId = 2,
            ValuePerMinAfterBuff = GetOutpostRewardAmount(user, CurrencyType.CharacterExp, 1, true) * 10000,
            ValuePerMinBeforeBuff = GetOutpostRewardAmount(user, CurrencyType.CharacterExp, 1, false) * 10000
        };
        foreach (int item in academyBuffs.BattleDataPercentages)
        {
            battleDataBuff.Buffs.Add(new NetTimeRewardBuff() { Tid = 22401, FunctionType = 2, SourceType = OutpostBuffSourceType.TacticAcademy, Value = item });
        }

        NetTimeReward xpBuff = new()
        {
            UseId = 3,
            ValuePerMinAfterBuff = GetOutpostRewardAmount(user, CurrencyType.UserExp, 1, true) * 10000,
            ValuePerMinBeforeBuff = GetOutpostRewardAmount(user, CurrencyType.UserExp, 1, false) * 10000
        };
        foreach (int item in academyBuffs.UserExpPercentages)
        {
            xpBuff.Buffs.Add(new NetTimeRewardBuff() { Tid = 22401, FunctionType = 2, SourceType = OutpostBuffSourceType.TacticAcademy, Value = item });
        }

        NetTimeReward coredustBuff = new()
        {
            UseId = 4,
            ValuePerMinAfterBuff = GetOutpostRewardAmount(user, CurrencyType.CharacterExp2, 60, true) * 100,
            ValuePerMinBeforeBuff = GetOutpostRewardAmount(user, CurrencyType.CharacterExp2, 60, false) * 100
        };
        foreach (int item in academyBuffs.CoreDustPercentages)
        {
            coredustBuff.Buffs.Add(new NetTimeRewardBuff() { Tid = 22401, FunctionType = 2, SourceType = OutpostBuffSourceType.TacticAcademy, Value = item });
        }

        res.Add(battleDataBuff);
        res.Add(goldBuff);
        res.Add(xpBuff);
        res.Add(coredustBuff);

        return res;
    }

    private static NetWholeTeamSlot? LookupCharacter(User user, long csn, int slot)
    {
        if (csn == 0) return new() { Slot = slot };

        NetWholeTeamSlot result = new();

        CharacterModel? c = user.GetCharacterBySerialNumber(csn);
        if (c == null) return new() { Slot = slot };

        return new NetWholeTeamSlot()
        {
            CostumeId = c.CostumeId,
            Csn = csn,
            Lv = c.Level,
            Slot = slot,
            Tid = c.Tid,
            //UserFavoriteItem: TODO
        };
    }

    internal static int GetDisplayedTeamCombat(User user) =>
        (int)Math.Min(int.MaxValue, user.RepresentationTeamDataNew.Sum(csn => (long)FormulaUtils.CalculateCP(user, csn)));

    internal static NetWholeUserTeamData GetDisplayedTeam(User user)
    {
        NetWholeUserTeamData result = new() { TeamNumber = 1, Type = 2 };

        if (user.RepresentationTeamDataNew.Length == 5)
        {
            result.Slots.Add(LookupCharacter(user, user.RepresentationTeamDataNew[0], 1));
            result.Slots.Add(LookupCharacter(user, user.RepresentationTeamDataNew[1], 2));
            result.Slots.Add(LookupCharacter(user, user.RepresentationTeamDataNew[2], 3));
            result.Slots.Add(LookupCharacter(user, user.RepresentationTeamDataNew[3], 4));
            result.Slots.Add(LookupCharacter(user, user.RepresentationTeamDataNew[4], 5));
        }

        result.TeamCombat = GetDisplayedTeamCombat(user);

        return result;
    }

    public static NetRewardData UseLootBox(User user, int boxId, int count)
    {
        ItemConsumeRecord? cItem = GameData.Instance.ConsumableItems.Where(x => x.Value.Id == boxId).FirstOrDefault().Value ?? throw new Exception("cannot find box Id " + boxId);

        if (cItem.UseType != ItemUseType.ItemRandomBox) throw new Exception("expected random box");

        // find matching probability entries
        ItemRandomRecord[] probabilityEntries = [.. GameData.Instance.RandomItem.Values.Where(x => x.GroupId == cItem.UseId)];
        if (probabilityEntries.Length == 0) throw new Exception($"cannot find any probability entries with ID {cItem.UseId}, box ID: {cItem.Id}");

        // run probability as many times as needed
        NetRewardData ret = new() { PassPoint = new() };
        for (int i = 0; i < count; i++)
        {
            ItemRandomRecord winningRecord = Rng.PickWeightedItem(probabilityEntries);

            Logging.WriteLine($"LootBox {boxId}: Won item - Type: {winningRecord.RewardType}, ID: {winningRecord.RewardId}, Value: {winningRecord.RewardValueMin}", LogType.Info);

            if (winningRecord.RewardValueMin != winningRecord.RewardValueMax)
            {
                Logging.WriteLine("TODO: RewardValueMax", LogType.Warning);
            }

            if (winningRecord.RewardType == RewardType.Currency)
                RewardUtils.AddSingleCurrencyObject(user, ref ret, (CurrencyType)winningRecord.RewardId, winningRecord.RewardValueMin);
            else
                RewardUtils.AddSingleObject(user, ref ret, winningRecord.RewardId, winningRecord.RewardType, winningRecord.RewardValueMin);
        }
        JsonDb.Save();

        return ret;
    }

    public static NetRewardData UseSelectBox(User user, int boxId, RepeatedField<NetItemSelectOption> selectedBoxContent, int amount = 0)
    {
        ItemConsumeRecord? cItem = GameData.Instance.ConsumableItems
            .Where(x => x.Value.Id == boxId).FirstOrDefault().Value
            ?? throw new Exception("cannot find SelectBox Id " + boxId);
        switch (cItem.UseType)
        {
            case ItemUseType.SelectBox:
                {
                    SelectOptionData[] selectBoxContent = [.. GameData.Instance.SelectItem.GetValueOrDefault(cItem.UseId)?.SelectOption
            .Where(x=> x.SelectType != RewardType.None)];

                    var filtered = selectedBoxContent.Where((item, index) => index == 0
                    || item.Id != 0 && item.Count > 0).ToList();

                    var selectedItems = filtered.Select((item, index) =>
                    (selectedBox: selectBoxContent[item.Id], count: item.Count)).ToList();

                    NetRewardData reward = new();
                    foreach (var (selectedBox, count) in selectedItems)
                    {
                        RewardUtils.AddSingleObject(user, ref reward, selectedBox.SelectId,
                            selectedBox.SelectType, selectedBox.SelectValue * count);
                    }

                    JsonDb.Save();
                    return reward;
                }

            case ItemUseType.SelectBoxRowCharacter:
                {
                    var selectedCharacter = GameData.Instance.SelectRowItem.GetValueOrDefault(selectedBoxContent.FirstOrDefault().Id);
                    NetRewardData reward = new();
                    RewardUtils.AddSingleObject(user, ref reward, selectedCharacter.SelectId, selectedCharacter.SelectType, selectedBoxContent.FirstOrDefault().Count);
                    JsonDb.Save();
                    return reward;
                }
        }
        throw new Exception("expected select box");
    }

    public static NetRewardData UseBundleBox(User user, int boxId, int count)
    {
        ItemConsumeRecord? cItem = GameData.Instance.ConsumableItems
            .Where(x => x.Value.Id == boxId).FirstOrDefault().Value
            ?? throw new Exception("cannot find BundleBox Id " + boxId);
        if (cItem.UseType != ItemUseType.BundleBox) throw new Exception("expected bundle box");

        var bundleBoxContent = GameData.Instance.BundleBox.GetValueOrDefault(cItem.UseId);
        NetRewardData rewardData = new();
        foreach (var reward in bundleBoxContent.Rewards)
        {
            RewardUtils.AddSingleObject(user, ref rewardData, reward.RewardId,
                reward.RewardType, reward.RewardValue * count);
        }
        JsonDb.Save();
        return rewardData;
    }
}
